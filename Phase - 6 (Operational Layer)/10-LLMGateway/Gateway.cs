using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MafLearning.Shared;
using Microsoft.Extensions.AI;
using StackExchange.Redis;

namespace LLMGateway;

// ════════════════════════════════════════════════════════════════════════════════════
//  THE GATEWAY PIPELINE — every request passes these steps in order:
//
//   ① authenticate   virtual key  → tenant + plan          (401)
//   ② authorize      model alias allowed for the plan?      (403)
//   ③ rate limit     Redis counter per tenant per minute    (429 + Retry-After)
//   ④ budget         Redis spend per tenant per month       (402)
//   ⑤ cache          Redis exact-match, tenant-scoped       (x-gateway-cache: HIT)
//   ⑥ route          alias → [primary, fallback] models     (x-gateway-model)
//   ⑦ meter          tokens × price → Redis spend           (x-gateway-cost-usd)
//
//  All state lives in Redis, so you can run many gateway replicas.
// ════════════════════════════════════════════════════════════════════════════════════

/// <summary>A key handed to an app/team instead of the real provider key.</summary>
public sealed record VirtualKey(string Tenant, string[] AllowedAliases, int RequestsPerMinute, decimal MonthlyBudgetUsd);

public sealed record Price(decimal InputPerMillion, decimal OutputPerMillion);

/// <summary>Where an alias is routed, and what it costs (illustrative list prices).</summary>
public sealed record ModelRoute(string Alias, IReadOnlyList<string> Models, Price Price);

public sealed class GatewayOptions
{
    public Dictionary<string, VirtualKey> Keys { get; } = new()
    {
        ["vk-contoso-prod"] = new("contoso", ["smart", "fast"], RequestsPerMinute: 100, MonthlyBudgetUsd: 50m),
        ["vk-fabrikam-free"] = new("fabrikam", ["fast"], RequestsPerMinute: 3, MonthlyBudgetUsd: 1m),
        ["vk-tailspin-trial"] = new("tailspin", ["smart"], RequestsPerMinute: 100, MonthlyBudgetUsd: 0.0001m),
    };

    public Dictionary<string, ModelRoute> Routes { get; } = new()
    {
        ["smart"] = new("smart", [AIClients.Config.Model, AIClients.Config.FallbackModel], new Price(3.00m, 15.00m)),
        ["fast"] = new("fast", [AIClients.Config.FallbackModel], new Price(0.15m, 0.60m)),
    };

    /// <summary>Redis key prefix. Demo runs use a unique prefix so reruns start clean.</summary>
    public string RedisPrefix { get; set; } = "gw:";
    public TimeSpan CacheTtl { get; set; } = TimeSpan.FromMinutes(10);
}

/// <summary>Talks to the real providers. Offline mode swaps in fake ones.</summary>
public interface IUpstreams
{
    IChatClient Get(string model);
}

public sealed class LiveUpstreams : IUpstreams
{
    private readonly Dictionary<string, IChatClient> clients = [];
    public IChatClient Get(string model)
    {
        lock (clients)
            return clients.TryGetValue(model, out IChatClient? c) ? c : clients[model] = AIClients.CreateChatClient(model, useCache: false);
    }
}

/// <summary>Deterministic upstream models. Set <see cref="PrimaryDown"/> to simulate an outage.</summary>
public sealed class FakeUpstreams : IUpstreams
{
    public bool PrimaryDown { get; set; }
    public int Calls;

    public IChatClient Get(string model) => new ScriptedChatClient((messages, _) =>
    {
        Interlocked.Increment(ref Calls);
        if (PrimaryDown && model == AIClients.Config.Model)
            throw new HttpRequestException("upstream 503", null, HttpStatusCode.ServiceUnavailable);
        string q = ScriptedChatClient.LastUserText(messages);
        return ScriptedChatClient.Reply($"[{model}] answer to: {q}", inputTokens: 20 + q.Length / 4, outputTokens: 15);
    }, model);
}

public sealed class GatewayException(int status, string code, string message, TimeSpan? retryAfter = null) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

public sealed record GatewayResult(ChatResponse Response, string Model, bool CacheHit, decimal CostUsd, string Tenant);

public sealed class GatewayPipeline(GatewayOptions options, IConnectionMultiplexer redis, IUpstreams upstreams, ILogger<GatewayPipeline> log)
{
    private IDatabase Db => redis.GetDatabase();
    private string P => options.RedisPrefix;

    public async Task<GatewayResult> HandleAsync(string? apiKey, string alias, List<ChatMessage> messages, ChatOptions chatOptions, CancellationToken ct)
    {
        // ① authenticate
        if (apiKey is null || !options.Keys.TryGetValue(apiKey, out VirtualKey? key))
            throw new GatewayException(401, "invalid_api_key", "Unknown virtual key.");

        // ② authorize
        if (!options.Routes.TryGetValue(alias, out ModelRoute? route) || !key.AllowedAliases.Contains(alias))
            throw new GatewayException(403, "model_not_allowed", $"Tenant '{key.Tenant}' may use: {string.Join(", ", key.AllowedAliases)}.");

        // ③ rate limit (fixed 1-minute window, shared by all replicas)
        long minute = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60;
        string rlKey = $"{P}rl:{key.Tenant}:{minute}";
        long count = await Db.StringIncrementAsync(rlKey);
        if (count == 1) await Db.KeyExpireAsync(rlKey, TimeSpan.FromSeconds(65));
        if (count > key.RequestsPerMinute)
            throw new GatewayException(429, "rate_limited", $"Limit {key.RequestsPerMinute} requests/min.", TimeSpan.FromSeconds(60 - DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 60));

        // ④ budget
        decimal spent = await SpentAsync(key.Tenant);
        if (spent >= key.MonthlyBudgetUsd)
            throw new GatewayException(402, "budget_exceeded", $"Monthly budget ${key.MonthlyBudgetUsd} reached (spent ${spent:0.000000}).");

        // ⑤ cache (tenant + alias + messages + options)
        string cacheKey = $"{P}cache:{CacheKey(key.Tenant, alias, messages, chatOptions)}";
        if (await Db.StringGetAsync(cacheKey) is { HasValue: true } cached)
        {
            CachedAnswer hit = JsonSerializer.Deserialize<CachedAnswer>(cached.ToString())!;
            return new GatewayResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, hit.Text)) { ModelId = hit.Model }, hit.Model, true, 0m, key.Tenant);
        }

        // ⑥ route with fallback
        (ChatResponse response, string model) = await RouteAsync(route, messages, chatOptions, ct);

        // ⑦ meter
        decimal cost = (response.Usage?.InputTokenCount ?? 0) * route.Price.InputPerMillion / 1_000_000m
                     + (response.Usage?.OutputTokenCount ?? 0) * route.Price.OutputPerMillion / 1_000_000m;
        await Db.StringIncrementAsync(SpendKey(key.Tenant), (long)(cost * 1_000_000m));   // stored in micro-dollars
        await Db.StringSetAsync(cacheKey, JsonSerializer.Serialize(new CachedAnswer(response.Text, model)), options.CacheTtl);

        log.LogInformation("tenant={Tenant} alias={Alias} model={Model} in={In} out={Out} cost={Cost}",
            key.Tenant, alias, model, response.Usage?.InputTokenCount, response.Usage?.OutputTokenCount, cost);
        return new GatewayResult(response, model, false, cost, key.Tenant);
    }

    public async Task<decimal> SpentAsync(string tenant) => (long)(await Db.StringGetAsync(SpendKey(tenant)) is { HasValue: true } v ? (long)v : 0L) / 1_000_000m;

    private string SpendKey(string tenant) => $"{P}spend:{tenant}:{DateTime.UtcNow:yyyyMM}";

    private async Task<(ChatResponse, string)> RouteAsync(ModelRoute route, List<ChatMessage> messages, ChatOptions chatOptions, CancellationToken ct)
    {
        Exception? last = null;
        foreach (string model in route.Models)
        {
            try
            {
                var sw = Stopwatch.StartNew();
                ChatResponse r = await upstreams.Get(model).GetResponseAsync(messages, chatOptions, ct);
                log.LogDebug("{Model} answered in {Ms} ms", model, sw.ElapsedMilliseconds);
                return (r, model);
            }
            catch (Exception ex) when (ex is HttpRequestException or System.ClientModel.ClientResultException)
            {
                log.LogWarning("upstream {Model} failed: {Error} → trying next", model, ex.Message);
                last = ex;
            }
        }
        throw new GatewayException(502, "upstream_unavailable", $"All models for '{route.Alias}' failed: {last?.Message}");
    }

    private static string CacheKey(string tenant, string alias, List<ChatMessage> messages, ChatOptions o)
    {
        string material = JsonSerializer.Serialize(new { tenant, alias, o.Temperature, o.MaxOutputTokens, m = messages.Select(m => new { r = m.Role.Value, t = m.Text }) });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
    }

    private sealed record CachedAnswer(string Text, string Model);
}

// ── OpenAI wire format (just the parts we need) ───────────────────────────────────────

public sealed record WireMessage(string Role, JsonElement Content);

public sealed record ChatCompletionRequest(
    string Model,
    List<WireMessage> Messages,
    float? Temperature,
    [property: JsonPropertyName("max_tokens")] int? MaxTokens,
    [property: JsonPropertyName("max_completion_tokens")] int? MaxCompletionTokens,
    bool? Stream)
{
    public List<ChatMessage> ToChatMessages() => [.. Messages.Select(m => new ChatMessage(new ChatRole(m.Role == "developer" ? "system" : m.Role), TextOf(m.Content)))];

    // "content" can be a plain string or an array of parts: [{ "type":"text", "text":"…" }]
    private static string TextOf(JsonElement content) => content.ValueKind switch
    {
        JsonValueKind.String => content.GetString() ?? "",
        JsonValueKind.Array => string.Concat(content.EnumerateArray()
            .Where(p => p.TryGetProperty("type", out JsonElement t) && t.GetString() == "text")
            .Select(p => p.GetProperty("text").GetString())),
        _ => "",
    };
}

public static class Wire
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static object Completion(GatewayResult r) => new
    {
        id = $"chatcmpl-{Guid.NewGuid():N}",
        @object = "chat.completion",
        created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        model = r.Model,
        choices = new[] { new { index = 0, message = new { role = "assistant", content = r.Response.Text }, finish_reason = "stop" } },
        usage = new
        {
            prompt_tokens = r.Response.Usage?.InputTokenCount ?? 0,
            completion_tokens = r.Response.Usage?.OutputTokenCount ?? 0,
            total_tokens = r.Response.Usage?.TotalTokenCount ?? 0,
        },
    };

    public static object Error(string code, string message) => new { error = new { message, type = code, code } };
}
