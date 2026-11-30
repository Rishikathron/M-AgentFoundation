using System.Diagnostics;
using System.Security.Claims;
using System.Threading.RateLimiting;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.AI;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using StackExchange.Redis;

namespace ProductionCaseStudy;

public sealed record ServiceOptions(string Urls, string RedisPrefix, bool Live, bool Quiet, List<Activity>? CapturedSpans = null);

public sealed record ChatRequest(string Message, string? ConversationId = null);
public sealed record ChatReply(string ConversationId, string Reply, string[] Models, long InputTokens, long OutputTokens, decimal CostUsd, string? TraceId);
public sealed record ChaosRequest(bool PrimaryDown);

/// <summary>
/// The composition root: every production concern is registered here, in request order.
///
///   HTTP ─▶ auth (tenant) ─▶ rate limit (per tenant) ─▶ /api/chat
///            └▶ agent per tenant (tools, guards, audit) ─▶ Redis session
///                 └▶ model pipeline: budget/cost ─▶ OTel ─▶ primary ⇄ backup
/// </summary>
public static class SupportService
{
    public static WebApplication Build(ServiceOptions options)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.WebHost.UseUrls(options.Urls);
        builder.Logging.ClearProviders();
        if (!options.Quiet) builder.Logging.AddJsonConsole();          // structured logs for Log Analytics / Loki / ELK
        builder.Logging.SetMinimumLevel(options.Quiet ? LogLevel.Critical : LogLevel.Warning);
        IServiceCollection services = builder.Services;

        // ── Infrastructure ────────────────────────────────────────────────────────────
        var redis = ConnectionMultiplexer.Connect(LocalInfra.RedisConnectionString);
        services.AddSingleton<IConnectionMultiplexer>(redis);
        services.AddSingleton<AgentSessionStore>(new RedisAgentSessionStore(redis, options.RedisPrefix + "sessions:", TimeSpan.FromHours(4)));
        services.AddSingleton(new UsageStore(redis, options.RedisPrefix + "usage:"));
        services.AddSingleton<ChaosSwitch>();
        services.AddSingleton<AuditLog>();
        services.AddHttpContextAccessor();
        services.AddProblemDetails();

        // ── Layer 1: authentication → tenant claims ───────────────────────────────────
        services.AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, null);
        services.AddAuthorization();

        // ── Layer 2: rate limiting, one bucket per tenant, size from the tenant's plan ─
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy("per-tenant", http =>
            {
                Tenant? tenant = http.User.TryGetTenant();
                return RateLimitPartition.GetFixedWindowLimiter(tenant?.Id ?? "anonymous", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = tenant?.RequestsPer10Seconds ?? 1,
                    Window = TimeSpan.FromSeconds(10),
                    QueueLimit = 0,
                });
            });
            limiter.OnRejected = async (context, ct) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
                    context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                await context.HttpContext.Response.WriteAsJsonAsync(new { title = "Too many requests", status = 429 }, ct);
            };
        });

        // ── Layer 4: model pipeline (singleton, shared by all agents) ─────────────────
        IChatClient primary = options.Live ? AIClients.CreateChatClient(useCache: false) : FakeModels.Create("primary-model");
        IChatClient backup = options.Live ? AIClients.CreateChatClient(AIClients.Config.FallbackModel, useCache: false) : FakeModels.Create("backup-model");
        services.AddSingleton(sp =>
            new FallbackChatClient(primary, backup, sp.GetRequiredService<ChaosSwitch>(), sp.GetRequiredService<ILoggerFactory>().CreateLogger("ModelFallback"))
                .AsBuilder()
                .Use(inner => new UsageMeter(inner, sp.GetRequiredService<UsageStore>(), sp.GetRequiredService<IHttpContextAccessor>()))
                .UseOpenTelemetry(sourceName: Telemetry.SourceName)
                .Build(sp));
        services.AddSingleton<SupportAgentFactory>();

        // ── Layer 6: observability + health ───────────────────────────────────────────
        services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService("support-agent"))
            .WithTracing(tracing =>
            {
                tracing.AddSource(Telemetry.SourceName)
                       .AddAspNetCoreInstrumentation(o => o.Filter = http => http.Request.Path.StartsWithSegments("/api"));
                if (options.CapturedSpans is not null) tracing.AddInMemoryExporter(options.CapturedSpans);
                if (Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT") is not null) tracing.AddOtlpExporter();
            });
        services.AddHealthChecks().AddCheck<RedisHealthCheck>("redis", tags: ["ready"]);

        // ── Middleware pipeline (order matters) ───────────────────────────────────────
        WebApplication app = builder.Build();
        // Unhandled → RFC 7807 problem+json, no stack traces leaked. Bad input (e.g. malformed JSON) stays a 400.
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();           // after auth, so the tenant is known

        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });             // process is up
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") }); // dependencies OK

        RouteGroupBuilder api = app.MapGroup("/api").RequireAuthorization().RequireRateLimiting("per-tenant");
        api.MapPost("/chat", ChatAsync);
        api.MapDelete("/conversations/{conversationId}", DeleteConversationAsync);
        api.MapGet("/usage", async (ClaimsPrincipal user, UsageStore usage) => await usage.GetAsync(user.GetTenant().Id));
        api.MapGet("/audit", (ClaimsPrincipal user, AuditLog audit) => audit.For(user.GetTenant().Id));

        if (app.Environment.IsDevelopment())
            app.MapPost("/admin/chaos", (ChaosRequest request, ChaosSwitch chaos) => { chaos.PrimaryDown = request.PrimaryDown; return Results.NoContent(); });

        return app;
    }

    private static async Task<IResult> ChatAsync(
        ChatRequest request, ClaimsPrincipal user, HttpContext http,
        SupportAgentFactory factory, AgentSessionStore sessions, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Message) || request.Message.Length > 4_000)
            return Results.Problem("'message' is required (max 4000 characters).", statusCode: 400);

        Tenant tenant = user.GetTenant();
        var agent = new AIHostAgent(factory.Create(user), sessions, SupportAgentFactory.AgentName);

        // The tenant is part of the key: a conversation id from another tenant finds nothing.
        string conversationId = request.ConversationId ?? Guid.NewGuid().ToString("N");
        AgentSessionStoreKey key = new AgentSessionStoreKey(conversationId, null).WithPartition("tenant", tenant.Id);
        AgentSession session = await agent.GetOrCreateSessionAsync(key, ct);

        AgentResponse response;
        try
        {
            response = await agent.RunAsync(request.Message, session, cancellationToken: ct);
        }
        catch (BudgetExceededException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status402PaymentRequired, title: "Monthly token budget exceeded");
        }
        await agent.SaveSessionAsync(key, session, ct);

        RequestUsage usage = RequestUsage.For(http);
        return Results.Ok(new ChatReply(conversationId, response.Text, [.. usage.Models], usage.InputTokens, usage.OutputTokens,
            Math.Round(usage.CostUsd, 6), Activity.Current?.TraceId.ToString()));
    }

    private static async Task<IResult> DeleteConversationAsync(
        string conversationId, ClaimsPrincipal user, SupportAgentFactory factory, AgentSessionStore sessions, CancellationToken ct)
    {
        AgentSessionStoreKey key = new AgentSessionStoreKey(conversationId, null).WithPartition("tenant", user.GetTenant().Id);
        await sessions.DeleteSessionAsync(new AIHostAgent(factory.Create(user), sessions, SupportAgentFactory.AgentName), key, ct);
        return Results.NoContent();   // GDPR "right to be forgotten" starts here
    }
}
