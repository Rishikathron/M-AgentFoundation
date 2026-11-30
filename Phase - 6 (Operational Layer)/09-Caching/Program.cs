// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 6 · 09 — CACHING LLM RESPONSES                                          ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHY                                                                         ║
// ║    The cheapest, fastest LLM call is the one you never make. FAQs, repeated  ║
// ║    classification, and retried requests are often identical.                 ║
// ║                                                                              ║
// ║  THREE KINDS OF CACHE (from simple to clever)                                ║
// ║    1. Exact-match   – key = hash(messages + options). M.E.AI ships it:       ║
// ║                       builder.UseDistributedCache(IDistributedCache)         ║
// ║    2. Shared        – the same, stored in REDIS so every app instance        ║
// ║                       benefits, with a TTL so answers go stale safely         ║
// ║    3. Semantic      – key = MEANING. Embed the question, search Qdrant for a ║
// ║                       near-identical earlier question, reuse its answer      ║
// ║  (+ provider prompt caching: OpenAI/Anthropic cache long shared PREFIXES     ║
// ║     automatically — keep static instructions first. See README.)              ║
// ║                                                                              ║
// ║  WHAT NOT TO CACHE                                                           ║
// ║    • Calls with tools (answers depend on live data)                          ║
// ║    • Per-user / per-tenant answers under a shared key (data leak!)           ║
// ║                                                                              ║
// ║  Infra (Docker): Redis for demo 3, Qdrant + Ollama for demo 5.               ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Options;
using OllamaSharp;
using Qdrant.Client;
using Qdrant.Client.Grpc;

Ui.Title("Phase 6 · 09 — Caching");

await Ui.RunDemosAsync(
    ("Demo 1: Exact-match cache (in memory)", ExactMatchAsync),
    ("Demo 2: What is in the cache key?", CacheKeyAsync),
    ("Demo 3: Shared Redis cache with TTL (two app instances)", RedisCacheAsync),
    ("Demo 4: Safe caching — tenant-scoped keys, never cache tool calls", SafeCachingAsync),
    ("Demo 5: Semantic cache with Qdrant + embeddings", SemanticCacheAsync));

// A "slow, paid" fake model that tells us how often it was really called.
static ScriptedChatClient SlowLlm() => new(async (messages, _, ct) =>
{
    await Task.Delay(300, ct);
    return ScriptedChatClient.Reply($"Answer to: {ScriptedChatClient.LastUserText(messages)}");
});

static IDistributedCache InMemoryCache() => new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));

async Task<string> TimedAsync(AIAgent agent, string question)
{
    var sw = Stopwatch.StartNew();
    AgentResponse r = await agent.RunAsync(question);
    return $"{r.Text}  ({sw.ElapsedMilliseconds} ms)";
}

// ── Demo 1 ────────────────────────────────────────────────────────────────────────────
async Task ExactMatchAsync()
{
    ScriptedChatClient llm = SlowLlm();
    AIAgent agent = llm.AsBuilder()
        .UseDistributedCache(InMemoryCache())       // ← one line
        .Build()
        .AsAIAgent(name: "FAQ", instructions: "Answer support questions.");

    for (int i = 1; i <= 3; i++) Ui.Info($"call {i}: {await TimedAsync(agent, "What are your opening hours?")}");
    Ui.Info($"model calls: {llm.CallCount} of 3 — calls 2 and 3 came from the cache");
}

// ── Demo 2 ────────────────────────────────────────────────────────────────────────────
async Task CacheKeyAsync()
{
    ScriptedChatClient llm = SlowLlm();
    IChatClient cached = llm.AsBuilder().UseDistributedCache(InMemoryCache()).Build();

    AIAgent support = cached.AsAIAgent(name: "Support", instructions: "Answer support questions.");
    AIAgent pirate = cached.AsAIAgent(name: "Pirate", instructions: "Answer like a pirate.");

    await support.RunAsync("What are your opening hours?");
    Ui.Info($"same question, same agent      → model calls so far: {llm.CallCount}");
    await support.RunAsync("What are your opening hours?");
    Ui.Info($"identical again                → {llm.CallCount} (hit)");
    await support.RunAsync("what are your opening hours");
    Ui.Info($"different case/punctuation     → {llm.CallCount} (MISS — exact match is literal)");
    await pirate.RunAsync("What are your opening hours?");
    Ui.Info($"same question, other instructions → {llm.CallCount} (MISS — instructions are part of the key)");
    Ui.Info("Key = hash of ALL messages + ChatOptions (model, temperature, tools, instructions…).");
}

// ── Demo 3 ────────────────────────────────────────────────────────────────────────────
async Task RedisCacheAsync()
{
    await LocalInfra.RequireAsync("Redis", "127.0.0.1", 6379, LocalInfra.RedisDocker);

    // Each "instance" builds its own pipeline, exactly like two pods behind a load balancer.
    // Both point at the same Redis and key prefix. (The run id only keeps this demo repeatable.)
    string prefix = $"maf:llmcache:{DateTime.UtcNow.Ticks}:";
    IDistributedCache NewRedis() => new TtlCache(
        new RedisCache(Options.Create(new RedisCacheOptions { Configuration = LocalInfra.RedisConnectionString, InstanceName = prefix })),
        ttl: TimeSpan.FromSeconds(2));

    IDistributedCache redisA = NewRedis(), redisB = NewRedis();

    ScriptedChatClient modelA = SlowLlm(), modelB = SlowLlm();
    AIAgent instanceA = modelA.AsBuilder().UseDistributedCache(redisA).Build().AsAIAgent(name: "FAQ", instructions: "Answer support questions.");
    AIAgent instanceB = modelB.AsBuilder().UseDistributedCache(redisB).Build().AsAIAgent(name: "FAQ", instructions: "Answer support questions.");

    const string q = "Do you ship to Norway?";
    Ui.Info($"instance A: {await TimedAsync(instanceA, q)}");
    Ui.Info($"instance B: {await TimedAsync(instanceB, q)}   ← served from Redis, written by A");
    Ui.Info("waiting 2.5 s for the TTL to expire…");
    await Task.Delay(2500);
    Ui.Info($"instance B: {await TimedAsync(instanceB, q)}   ← expired, so the model was called again");
    Ui.Info($"model calls: A={modelA.CallCount}, B={modelB.CallCount}");
}

// ── Demo 4 ────────────────────────────────────────────────────────────────────────────
async Task SafeCachingAsync()
{
    // The "model" answers with the tenant's private data that RAG put into the prompt.
    var llm = new ScriptedChatClient((messages, options) =>
        options?.Tools is { Count: > 0 } && ScriptedChatClient.LastToolResult(messages) is null
            ? ScriptedChatClient.CallTool("get_stock_price", new Dictionary<string, object?> { ["symbol"] = "MSFT" })
            : ScriptedChatClient.Reply(ScriptedChatClient.LastToolResult(messages) is { } r ? $"MSFT is {r.Result}" : $"Your plan is {Tenant.Current switch { "contoso" => "Enterprise", _ => "Free" }}."));

    // ❌ naive: one shared key space → tenant B gets tenant A's cached answer
    AIAgent naive = llm.AsBuilder().UseDistributedCache(InMemoryCache()).Build().AsAIAgent(name: "Naive");
    Tenant.Current = "contoso"; Ui.Info($"naive  contoso  → {(await naive.RunAsync("What plan am I on?")).Text}");
    Tenant.Current = "fabrikam"; Ui.Warn($"naive  fabrikam → {(await naive.RunAsync("What plan am I on?")).Text}   ← LEAKED contoso's answer");

    // ✅ safe: tenant is part of the key, tool-calling requests are never cached
    IChatClient safe = llm.AsBuilder().Use(inner => new TenantSafeCachingChatClient(inner, InMemoryCache())).Build();
    AIAgent safeAgent = safe.AsAIAgent(name: "Safe");
    Tenant.Current = "contoso"; Ui.Info($"safe   contoso  → {(await safeAgent.RunAsync("What plan am I on?")).Text}");
    Tenant.Current = "fabrikam"; Ui.Info($"safe   fabrikam → {(await safeAgent.RunAsync("What plan am I on?")).Text}");

    int price = 400;
    AIAgent trader = safe.AsAIAgent(name: "Trader", tools: [AIFunctionFactory.Create(() => price++, "get_stock_price", "Live stock price")]);
    Ui.Info($"with tools #1  → {(await trader.RunAsync("Price of MSFT?")).Text}");
    Ui.Info($"with tools #2  → {(await trader.RunAsync("Price of MSFT?")).Text}   ← fresh value, not a stale cached one");
}

// ── Demo 5 ────────────────────────────────────────────────────────────────────────────
async Task SemanticCacheAsync()
{
    RetrievalSettings settings = RetrievalSettings.Load();
    await LocalInfra.RequireAsync("Qdrant", settings.QdrantEndpoint.Host, settings.QdrantEndpoint.Port, "docker run -d --name qdrant -p 6333:6333 -p 6334:6334 qdrant/qdrant");
    await LocalInfra.RequireAsync("Ollama", "127.0.0.1", settings.EmbeddingEndpoint.Port, $"ollama serve  (and: ollama pull {settings.EmbeddingModel})");

    using var cache = new SemanticCache(settings, threshold: 0.80f);
    await cache.ResetAsync();   // start empty so the demo is repeatable

    ScriptedChatClient llm = SlowLlm();
    AIAgent agent = llm.AsBuilder().Use(inner => new SemanticCachingChatClient(inner, cache, Ui.Info)).Build()
        .AsAIAgent(name: "FAQ", instructions: "Answer support questions.");

    foreach (string q in new[]
    {
        "How do I reset my password?",
        "I forgot my password, how can I reset it?",   // same meaning → hit
        "How can I change my password?",                // similar words, DIFFERENT task → risky false hit
        "How do I delete my account?",                  // different meaning → miss
    })
    {
        Ui.User(q);
        Ui.Agent("FAQ", await TimedAsync(agent, q));
    }
    Ui.Info($"model calls: {llm.CallCount} of 4.");
    Ui.Warn("'change password' reused the 'reset password' answer. Too low a threshold = wrong answers, too high = few hits.");
    Ui.Info("Production: threshold ~0.9+, cache only vetted FAQ-style answers, add TTL, measure the false-hit rate.");
}

// ══════════════════════════════════════════════════════════════════════════════════════

public static class Tenant
{
    private static readonly AsyncLocal<string?> current = new();
    public static string Current { get => current.Value ?? "none"; set => current.Value = value; }
}

/// <summary>Adds a fixed time-to-live to every entry the chat cache writes.</summary>
public sealed class TtlCache(IDistributedCache inner, TimeSpan ttl) : IDistributedCache
{
    private DistributedCacheEntryOptions Ttl => new() { AbsoluteExpirationRelativeToNow = ttl };
    public byte[]? Get(string key) => inner.Get(key);
    public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => inner.GetAsync(key, token);
    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => inner.Set(key, value, Ttl);
    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) => inner.SetAsync(key, value, Ttl, token);
    public void Refresh(string key) => inner.Refresh(key);
    public Task RefreshAsync(string key, CancellationToken token = default) => inner.RefreshAsync(key, token);
    public void Remove(string key) => inner.Remove(key);
    public Task RemoveAsync(string key, CancellationToken token = default) => inner.RemoveAsync(key, token);
}

/// <summary>M.E.AI's cache with two production rules: tenant in the key, and no caching when tools are offered.</summary>
public sealed class TenantSafeCachingChatClient(IChatClient inner, IDistributedCache storage) : DistributedCachingChatClient(inner, storage)
{
    protected override string GetCacheKey(IEnumerable<ChatMessage> messages, ChatOptions? options, params ReadOnlySpan<object?> additionalValues) =>
        base.GetCacheKey(messages, options, [.. additionalValues, $"tenant:{Tenant.Current}"]);

    protected override bool EnableCaching(IEnumerable<ChatMessage> messages, ChatOptions? options) =>
        options?.Tools is not { Count: > 0 } && base.EnableCaching(messages, options);
}

/// <summary>Stores (question vector → answer) in Qdrant and finds earlier questions with the same meaning.</summary>
public sealed class SemanticCache : IDisposable
{
    private readonly QdrantClient qdrant;
    private readonly IEmbeddingGenerator<string, Embedding<float>> embedder;
    private readonly string collection;
    private readonly int dimensions;

    public float Threshold { get; }

    public SemanticCache(RetrievalSettings settings, float threshold)
    {
        qdrant = new QdrantClient(settings.QdrantEndpoint, settings.QdrantApiKey);
        embedder = new OllamaApiClient(new Uri($"http://127.0.0.1:{settings.EmbeddingEndpoint.Port}"), settings.EmbeddingModel);
        collection = $"{settings.CollectionPrefix}_semantic_cache_{settings.Dimensions}";
        dimensions = settings.Dimensions;
        Threshold = threshold;
    }

    public async Task ResetAsync()
    {
        if (await qdrant.CollectionExistsAsync(collection)) await qdrant.DeleteCollectionAsync(collection);
        await qdrant.CreateCollectionAsync(collection, new VectorParams { Size = (ulong)dimensions, Distance = Distance.Cosine });
        await qdrant.CreatePayloadIndexAsync(collection, "scope", PayloadSchemaType.Keyword);
    }

    public async Task<(string? Answer, float Score, float[] Vector)> LookupAsync(string question, string scope, CancellationToken ct)
    {
        float[] vector = (await embedder.GenerateVectorAsync(question, cancellationToken: ct)).ToArray();
        IReadOnlyList<ScoredPoint> hits = await qdrant.QueryAsync(collection, query: vector, limit: 1, payloadSelector: true,
            filter: new Filter { Must = { new Condition { Field = new FieldCondition { Key = "scope", Match = new Match { Keyword = scope } } } } },
            cancellationToken: ct);

        ScoredPoint? best = hits.FirstOrDefault();
        return best is not null && best.Score >= Threshold
            ? (best.Payload["answer"].StringValue, best.Score, vector)
            : (null, best?.Score ?? 0f, vector);
    }

    public Task StoreAsync(string question, string answer, string scope, float[] vector, CancellationToken ct) =>
        qdrant.UpsertAsync(collection,
        [
            new PointStruct
            {
                Id = new PointId { Uuid = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{scope}\n{question}")).AsSpan(0, 16)).ToString() },
                Vectors = vector,
                Payload = { ["question"] = question, ["answer"] = answer, ["scope"] = scope, ["created"] = DateTimeOffset.UtcNow.ToString("O") },
            },
        ], wait: true, cancellationToken: ct);

    public void Dispose() { embedder.Dispose(); qdrant.Dispose(); }
}

/// <summary>Uses the semantic cache only for simple single-question, tool-free requests.</summary>
public sealed class SemanticCachingChatClient(IChatClient inner, SemanticCache cache, Action<string> log) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        List<ChatMessage> list = [.. messages];
        bool cacheable = options?.Tools is not { Count: > 0 } && list.Count(m => m.Role == ChatRole.User) == 1;
        if (!cacheable) return await base.GetResponseAsync(list, options, cancellationToken);

        string question = ScriptedChatClient.LastUserText(list);
        // Scope = everything that changes the right answer: instructions, model, tenant…
        string scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{options?.Instructions}|{options?.ModelId}|{Tenant.Current}")))[..16];

        (string? answer, float score, float[] vector) = await cache.LookupAsync(question, scope, cancellationToken);
        if (answer is not null)
        {
            log($"semantic HIT  (similarity {score:0.00} ≥ {cache.Threshold:0.00})");
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, answer)) { ModelId = "semantic-cache" };
        }

        log($"semantic MISS (best similarity {score:0.00} < {cache.Threshold:0.00}) → calling the model");
        ChatResponse response = await base.GetResponseAsync(list, options, cancellationToken);
        await cache.StoreAsync(question, response.Text, scope, vector, cancellationToken);
        return response;
    }
}
