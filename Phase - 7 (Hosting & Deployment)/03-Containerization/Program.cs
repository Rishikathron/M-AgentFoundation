// ╔══════════════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 7 · 03 — A CONTAINER-READY AGENT SERVICE                                        ║
// ╠══════════════════════════════════════════════════════════════════════════════════════╣
// ║  Everything a container platform (Docker, Kubernetes, Azure Container Apps) expects: ║
// ║    • config + secrets from ENVIRONMENT VARIABLES (AI__ApiKey, Redis__ConnectionString)║
// ║    • listens on 8080 as a NON-ROOT user (set in the Dockerfile)                      ║
// ║    • stateless: sessions live in Redis, so N replicas can serve one conversation     ║
// ║    • /health/live and /health/ready probes (+ a --healthcheck CLI for Docker)        ║
// ║    • structured JSON logs to stdout (the platform collects them)                     ║
// ║    • graceful shutdown on SIGTERM (finish in-flight agent runs, then exit)           ║
// ║                                                                                      ║
// ║  No AI__ApiKey → a built-in fake model, so the container runs without secrets.       ║
// ║  Read the Dockerfile and docker-compose.yml next, then run verify.ps1.               ║
// ╚══════════════════════════════════════════════════════════════════════════════════════╝
using System.ClientModel;
using AgentService;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenAI;
using StackExchange.Redis;

// Docker HEALTHCHECK runs "dotnet AgentService.dll --healthcheck" inside the container
// (the runtime image has no curl/wget — and shouldn't).
if (args.Contains("--healthcheck"))
{
    using var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
    try { return (await probe.GetAsync("http://127.0.0.1:8080/health/ready")).IsSuccessStatusCode ? 0 : 1; }
    catch { return 1; }
}

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// ── 1. Logs: JSON lines on stdout ─────────────────────────────────────────────────────
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o => o.IncludeScopes = true);

// ── 2. Graceful shutdown: on SIGTERM stop taking traffic, let running turns finish ────
builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(30));

// ── 3. Config from the environment ("AI__ApiKey" → AI:ApiKey) ─────────────────────────
string? apiKey = builder.Configuration["AI:ApiKey"];
IChatClient chatClient = string.IsNullOrWhiteSpace(apiKey)
    ? new FakeChatClient()
    : new OpenAIClient(new ApiKeyCredential(apiKey), new OpenAIClientOptions { Endpoint = new Uri(builder.Configuration["AI:Endpoint"] ?? "https://openrouter.ai/api/v1") })
        .GetChatClient(builder.Configuration["AI:Model"] ?? throw new InvalidOperationException("AI__Model is required"))
        .AsIChatClient();

builder.Services.AddChatClient(chatClient);
builder.AddAIAgent("support", "You are Contoso support. Remember what the user told you earlier. Be brief.");

// ── 4. Shared state: Redis ────────────────────────────────────────────────────────────
string redisConnection = builder.Configuration["Redis:ConnectionString"] ?? "localhost:6379";
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect($"{redisConnection},abortConnect=false"));   // don't crash at startup if Redis is late
builder.Services.AddSingleton<AgentSessionStore>(sp =>
    new RedisAgentSessionStore(sp.GetRequiredService<IConnectionMultiplexer>(), "maf:container:sessions:", TimeSpan.FromHours(1)));

// ── 5. Health: live = process up; ready = dependencies reachable ──────────────────────
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"])
    .AddCheck<RedisHealthCheck>("redis", tags: ["ready"]);

WebApplication app = builder.Build();
string instance = Environment.MachineName;   // in Docker = the container id → shows load balancing

app.Use(async (ctx, next) => { ctx.Response.Headers["X-Instance"] = instance; await next(ctx); });

app.MapGet("/", () => new { service = "maf-agent-service", instance, model = chatClient.GetService<ChatClientMetadata>()?.DefaultModelId ?? "fake" });

app.MapPost("/chat", async (ChatRequest request, IServiceProvider sp, AgentSessionStore sessions, ILogger<Program> log, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Message)) return Results.Problem("message is required", statusCode: 400);

    var agent = new AIHostAgent(sp.GetRequiredKeyedService<AIAgent>("support"), sessions, "support");
    string conversationId = request.ConversationId ?? Guid.NewGuid().ToString("N");
    var key = new AgentSessionStoreKey(conversationId, null);

    AgentSession session = await agent.GetOrCreateSessionAsync(key, ct);
    AgentResponse response = await agent.RunAsync(request.Message, session, cancellationToken: ct);
    await agent.SaveSessionAsync(key, session, ct);

    log.LogInformation("Chat turn {ConversationId} on {Instance}, tokens={Tokens}", conversationId, instance, response.Usage?.TotalTokenCount);
    return Results.Ok(new ChatReply(conversationId, response.Text, instance));
});

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = c => c.Tags.Contains("live") });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });

await app.RunAsync();
return 0;

record ChatRequest(string? Message, string? ConversationId);
record ChatReply(string ConversationId, string Reply, string Instance);
