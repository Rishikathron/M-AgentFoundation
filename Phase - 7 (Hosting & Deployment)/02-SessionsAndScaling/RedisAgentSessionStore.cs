using System.Text.Json;
using Microsoft.Agents.AI;
using StackExchange.Redis;

namespace SessionsAndScaling;

/// <summary>
/// A production-style <see cref="AgentSessionStore"/> backed by Redis.
///
///   key   = {prefix}{agent}:{partition=value…}:{sessionId}     e.g. maf:sessions:support:tenant=contoso:abc123
///   value = the session JSON produced by agent.SerializeSessionAsync(...)
///   TTL   = sliding: every save pushes the expiry forward; idle conversations disappear by themselves
///
/// Any number of app instances can share it, so a conversation can continue on any instance.
/// (Redis is the common choice; Cosmos DB, SQL or Azure Table Storage work the same way.)
/// </summary>
public sealed class RedisAgentSessionStore(IConnectionMultiplexer redis, string prefix, TimeSpan timeToLive) : AgentSessionStore
{
    private IDatabase Db => redis.GetDatabase();

    public string KeyFor(AIAgent agent, AgentSessionStoreKey key)
    {
        string partitions = string.Join(":", (key.Partitions ?? new Dictionary<string, string>())
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => $"{p.Key}={p.Value}"));
        return $"{prefix}{agent.Name ?? "agent"}:{(partitions.Length > 0 ? partitions + ":" : "")}{key.SessionId}";
    }

    public override async ValueTask SaveSessionAsync(AIAgent agent, AgentSessionStoreKey key, AgentSession session, CancellationToken cancellationToken = default)
    {
        JsonElement json = await agent.SerializeSessionAsync(session, cancellationToken: cancellationToken);
        await Db.StringSetAsync(KeyFor(agent, key), json.GetRawText(), timeToLive);
    }

    public override async ValueTask<AgentSession?> GetSessionAsync(AIAgent agent, AgentSessionStoreKey key, CancellationToken cancellationToken = default)
    {
        RedisValue json = await Db.StringGetAsync(KeyFor(agent, key));
        if (json.IsNullOrEmpty) return null;

        using JsonDocument doc = JsonDocument.Parse(json.ToString());
        return await agent.DeserializeSessionAsync(doc.RootElement.Clone(), cancellationToken: cancellationToken);
    }

    public override async ValueTask DeleteSessionAsync(AIAgent agent, AgentSessionStoreKey key, CancellationToken cancellationToken = default) =>
        await Db.KeyDeleteAsync(KeyFor(agent, key));
}

/// <summary>
/// A distributed lock per conversation (Redis SET NX PX). Two instances must not run the same
/// conversation at the same time, or the second save overwrites the first ("lost update").
/// </summary>
public sealed class ConversationLock(IConnectionMultiplexer redis, string prefix)
{
    public async Task<IAsyncDisposable?> AcquireAsync(string conversationKey, TimeSpan wait, CancellationToken ct)
    {
        IDatabase db = redis.GetDatabase();
        string lockKey = $"{prefix}lock:{conversationKey}";
        string token = Guid.NewGuid().ToString("N");
        DateTime deadline = DateTime.UtcNow + wait;

        while (DateTime.UtcNow < deadline)
        {
            // Expiry protects against a crashed instance holding the lock forever.
            if (await db.LockTakeAsync(lockKey, token, TimeSpan.FromSeconds(30)))
                return new Releaser(db, lockKey, token);
            await Task.Delay(50, ct);
        }
        return null;
    }

    private sealed class Releaser(IDatabase db, string key, string token) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await db.LockReleaseAsync(key, token);
    }
}
