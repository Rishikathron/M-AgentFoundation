using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace AgentService;

/// <summary>Redis-backed AgentSessionStore (same idea as lesson 02, kept local so the image is self-contained).</summary>
public sealed class RedisAgentSessionStore(IConnectionMultiplexer redis, string prefix, TimeSpan timeToLive) : AgentSessionStore
{
    private string KeyFor(AIAgent agent, AgentSessionStoreKey key) => $"{prefix}{agent.Name}:{key.SessionId}";

    public override async ValueTask SaveSessionAsync(AIAgent agent, AgentSessionStoreKey key, AgentSession session, CancellationToken cancellationToken = default)
    {
        JsonElement json = await agent.SerializeSessionAsync(session, cancellationToken: cancellationToken);
        await redis.GetDatabase().StringSetAsync(KeyFor(agent, key), json.GetRawText(), timeToLive);
    }

    public override async ValueTask<AgentSession?> GetSessionAsync(AIAgent agent, AgentSessionStoreKey key, CancellationToken cancellationToken = default)
    {
        RedisValue json = await redis.GetDatabase().StringGetAsync(KeyFor(agent, key));
        if (json.IsNullOrEmpty) return null;
        using JsonDocument doc = JsonDocument.Parse(json.ToString());
        return await agent.DeserializeSessionAsync(doc.RootElement.Clone(), cancellationToken: cancellationToken);
    }

    public override async ValueTask DeleteSessionAsync(AIAgent agent, AgentSessionStoreKey key, CancellationToken cancellationToken = default) =>
        await redis.GetDatabase().KeyDeleteAsync(KeyFor(agent, key));
}

/// <summary>Readiness depends on Redis: without it we can't load conversations, so don't take traffic.</summary>
public sealed class RedisHealthCheck(IConnectionMultiplexer redis) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            TimeSpan ping = await redis.GetDatabase().PingAsync();
            return HealthCheckResult.Healthy($"redis ping {ping.TotalMilliseconds:0.0} ms");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("redis unreachable", ex);
        }
    }
}

/// <summary>Used when no AI__ApiKey is configured: lets you test the deployment without secrets or quota.</summary>
public sealed class FakeChatClient : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        List<ChatMessage> list = [.. messages];
        int earlier = list.Count(m => m.Role == ChatRole.User) - 1;
        string last = list.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? "";
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,
            $"(fake model) You said \"{last}\". I can see {earlier} earlier message(s) in this conversation.")) { ModelId = "fake" });
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (ChatResponseUpdate update in (await GetResponseAsync(messages, options, cancellationToken)).ToChatResponseUpdates()) yield return update;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => serviceType.IsInstanceOfType(this) ? this : null;
    public void Dispose() { }
}
