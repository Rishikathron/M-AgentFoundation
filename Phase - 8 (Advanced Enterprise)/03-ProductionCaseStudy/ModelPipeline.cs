using System.ClientModel;
using System.Net;
using System.Text.RegularExpressions;
using MafLearning.Shared;
using Microsoft.Extensions.AI;
using StackExchange.Redis;

namespace ProductionCaseStudy;

// ═══════════════════════════════════════════════════════════════════════════════════════
//  LAYER 4 — THE MODEL PIPELINE (a mini LLM gateway in front of every model call)
//
//      UsageMeter  ──▶  OpenTelemetry  ──▶  FallbackChatClient ──▶ primary model
//      (budget, cost)    (chat spans)                         └──▶ backup model
//
//  Phase 6 · 07/08/10 explain each piece in depth; here they are wired together.
// ═══════════════════════════════════════════════════════════════════════════════════════

/// <summary>Chaos-engineering switch (Development only) to prove the fallback works.</summary>
public sealed class ChaosSwitch
{
    public volatile bool PrimaryDown;
}

/// <summary>Primary model failed or timed out → answer from the backup model instead.</summary>
public sealed class FallbackChatClient(IChatClient primary, IChatClient backup, ChaosSwitch chaos, ILogger logger)
    : DelegatingChatClient(primary)
{
    private static readonly TimeSpan PrimaryTimeout = TimeSpan.FromSeconds(30);

    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        List<ChatMessage> history = [.. messages];
        try
        {
            if (chaos.PrimaryDown) throw new HttpRequestException("Primary model unavailable (chaos)", null, HttpStatusCode.ServiceUnavailable);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(PrimaryTimeout);
            return await base.GetResponseAsync(history, options, timeout.Token);
        }
        catch (Exception ex) when (IsTransient(ex) && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Primary model failed ({Error}); falling back to the backup model", ex.Message);
            return await backup.GetResponseAsync(history, options, cancellationToken);
        }
    }

    // This API does not stream. A streaming endpoint would need the same fallback (and metering) here.
    public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Streaming is not enabled for this service.");

    private static bool IsTransient(Exception ex) => ex is HttpRequestException or TimeoutException or OperationCanceledException
        || (ex is ClientResultException { Status: 408 or 429 or >= 500 });
}

public sealed class BudgetExceededException(string tenant, long used, long budget)
    : Exception($"Tenant '{tenant}' used {used:N0} of its {budget:N0} monthly tokens.");

/// <summary>Enforces each tenant's token budget and records tokens + cost per tenant and per request.</summary>
public sealed class UsageMeter(IChatClient inner, UsageStore store, IHttpContextAccessor accessor) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        HttpContext? http = accessor.HttpContext;
        Tenant? tenant = http?.User.TryGetTenant();

        if (tenant is not null)
        {
            long used = (await store.GetAsync(tenant.Id)).Tokens;
            if (used >= tenant.MonthlyTokenBudget) throw new BudgetExceededException(tenant.Id, used, tenant.MonthlyTokenBudget);
        }

        ChatResponse response = await base.GetResponseAsync(messages, options, cancellationToken);

        long input = response.Usage?.InputTokenCount ?? 0, output = response.Usage?.OutputTokenCount ?? 0;
        decimal cost = Pricing.CostUsd(response.ModelId, input, output);
        if (tenant is not null) await store.AddAsync(tenant.Id, input + output, cost);
        if (http is not null) RequestUsage.For(http).Add(response.ModelId ?? "unknown", input, output, cost);
        return response;
    }

    public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Streaming is not enabled for this service.");
}

public static class Pricing
{
    // USD per 1M tokens (input, output). Keep this in config — providers change prices.
    private static readonly Dictionary<string, (decimal Input, decimal Output)> PerMillion = new(StringComparer.OrdinalIgnoreCase)
    {
        ["primary-model"] = (0.15m, 0.60m),
        ["backup-model"] = (0.05m, 0.20m),
    };

    public static decimal CostUsd(string? model, long input, long output)
    {
        (decimal inPrice, decimal outPrice) = model is not null && PerMillion.TryGetValue(model, out var p) ? p : (0.50m, 1.50m);
        return (input * inPrice + output * outPrice) / 1_000_000m;
    }
}

/// <summary>Monthly usage per tenant in Redis, shared by every instance of the service.</summary>
public sealed class UsageStore(IConnectionMultiplexer redis, string prefix)
{
    private IDatabase Db => redis.GetDatabase();

    private string Key(string tenant) => $"{prefix}{tenant}:{DateTime.UtcNow:yyyy-MM}";

    public async Task AddAsync(string tenant, long tokens, decimal costUsd)
    {
        string key = Key(tenant);
        // Integer micro-dollars: no floating-point drift when summing millions of requests.
        await Db.HashIncrementAsync(key, "tokens", tokens);
        await Db.HashIncrementAsync(key, "cost_micro_usd", (long)Math.Round(costUsd * 1_000_000m));
        await Db.HashIncrementAsync(key, "model_calls", 1);
        await Db.KeyExpireAsync(key, TimeSpan.FromDays(45));
    }

    public async Task<TenantUsage> GetAsync(string tenant)
    {
        HashEntry[] entries = await Db.HashGetAllAsync(Key(tenant));
        long Get(string name) => entries.FirstOrDefault(e => e.Name == name).Value is { IsNull: false } v ? (long)v : 0;
        return new TenantUsage(tenant, Get("tokens"), Get("cost_micro_usd") / 1_000_000m, Get("model_calls"));
    }
}

public sealed record TenantUsage(string Tenant, long Tokens, decimal CostUsd, long ModelCalls);

/// <summary>Usage of ONE HTTP request (an agent run may call the model several times).</summary>
public sealed class RequestUsage
{
    public HashSet<string> Models { get; } = [];
    public long InputTokens { get; private set; }
    public long OutputTokens { get; private set; }
    public decimal CostUsd { get; private set; }

    public static RequestUsage For(HttpContext http) =>
        (RequestUsage)(http.Items[nameof(RequestUsage)] ??= new RequestUsage());

    public void Add(string model, long input, long output, decimal cost)
    {
        lock (this) { Models.Add(model); InputTokens += input; OutputTokens += output; CostUsd += cost; }
    }
}

/// <summary>
/// Offline "LLMs" (primary + backup) that behave enough like a real model to exercise the
/// whole service: tool calls, memory from the session, and token usage.
/// Run with --live to use the real models from appsettings (primary + FallbackModel).
/// </summary>
public static partial class FakeModels
{
    public static IChatClient Create(string modelId) => new ScriptedChatClient((messages, options) => Respond(messages, options), modelId);

    private static ChatResponse Respond(IReadOnlyList<ChatMessage> messages, ChatOptions? options)
    {
        int inputTokens = 60 + messages.Sum(m => m.Text.Length) / 4;   // ~60 tokens of system prompt + tool schemas

        if (ScriptedChatClient.LastToolResult(messages) is { } toolResult)
            return Answer($"Here is what I found: {toolResult.Result}");

        string user = ScriptedChatClient.LastUserText(messages);
        bool HasTool(string name) => options?.Tools?.Any(t => t.Name == name) == true;

        if (OrderRegex().Match(user) is { Success: true } order)
        {
            string orderId = order.Groups[1].Value;
            if (user.Contains("refund", StringComparison.OrdinalIgnoreCase))
                return HasTool("refund_order")
                    ? Tool("refund_order", orderId)
                    : Answer("Sorry, refunds are not available on your plan. I've flagged this for a human agent.");
            return Tool("get_order", orderId);
        }

        List<string> userTexts = [.. messages.Where(m => m.Role == ChatRole.User).Select(m => m.Text)];
        string? name = userTexts.Select(t => NameRegex().Match(t)).Where(m => m.Success).Select(m => m.Groups[1].Value).LastOrDefault();
        if (user.Contains("my name", StringComparison.OrdinalIgnoreCase) && user.TrimEnd().EndsWith('?'))
            return Answer(name is null ? "I don't know your name yet." : $"Your name is {name}.");
        if (name is not null && NameRegex().IsMatch(user))
            return Answer($"Nice to meet you, {name}! How can I help with your orders?");

        return Answer("I can help you track orders and request refunds.");

        ChatResponse Answer(string text) => ScriptedChatClient.Reply(text, inputTokens, 5 + text.Length / 4);

        ChatResponse Tool(string tool, string orderId)
        {
            ChatResponse call = ScriptedChatClient.CallTool(tool, new Dictionary<string, object?> { ["orderId"] = orderId });
            call.Usage = new UsageDetails { InputTokenCount = inputTokens, OutputTokenCount = 15, TotalTokenCount = inputTokens + 15 };
            return call;
        }
    }

    [GeneratedRegex(@"order\s*#?(\d+)", RegexOptions.IgnoreCase)] private static partial Regex OrderRegex();
    [GeneratedRegex(@"(?:my name is|I'm)\s+(\w+)", RegexOptions.IgnoreCase)] private static partial Regex NameRegex();
}
