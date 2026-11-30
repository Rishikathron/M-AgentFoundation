// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 6 · 08 — RATE LIMITING & COST TRACKING                                  ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHY                                                                         ║
// ║    One runaway agent loop (or one abusive user) can burn a month's budget in ║
// ║    an hour, and providers throttle you per minute (RPM / TPM).               ║
// ║    So production systems: METER every call, LIMIT per user/tenant, and       ║
// ║    ENFORCE budgets — before the request reaches the provider.                ║
// ║                                                                              ║
// ║  BUILDING BLOCKS                                                             ║
// ║    • ChatResponse.Usage / AgentResponse.Usage → input/output token counts    ║
// ║    • System.Threading.RateLimiting (in-box .NET): token bucket, fixed/sliding║
// ║      window, concurrency, and PartitionedRateLimiter (one bucket per user)   ║
// ║    • A DelegatingChatClient to apply all of it to every model call           ║
// ║                                                                              ║
// ║  DEMOS (easy → production)                                                   ║
// ║    1. Read token usage and price it                                          ║
// ║    2. Cost ledger per tenant / user / model                                  ║
// ║    3. Requests-per-minute limit per user (token bucket, partitioned)         ║
// ║    4. Tokens-per-minute limit (permits = estimated tokens)                   ║
// ║    5. Concurrency limit (max in-flight calls)                                ║
// ║    6. Budgets: downgrade to a cheaper model at 80 %, block at 100 %          ║
// ║                                                                              ║
// ║  Offline: the ScriptedChatClient reports realistic token counts.             ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.RateLimiting;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 6 · 08 — Rate limiting & cost tracking");

await Ui.RunDemosAsync(
    ("Demo 1: Token usage → cost", UsageToCostAsync),
    ("Demo 2: Cost ledger per tenant / user / model", CostLedgerAsync),
    ("Demo 3: Requests-per-minute limit per user", RequestRateLimitAsync),
    ("Demo 4: Tokens-per-minute limit", TokenRateLimitAsync),
    ("Demo 5: Concurrency limit", ConcurrencyLimitAsync),
    ("Demo 6: Budgets — downgrade, then block", BudgetAsync));

// A fake LLM that charges ~1 token per 4 characters, like real tokenizers roughly do.
static ScriptedChatClient FakeLlm(string modelId = "gpt-4o") => new((messages, _) =>
{
    int input = Tokens.Estimate(string.Concat(messages.Select(m => m.Text)));
    return ScriptedChatClient.Reply("Here is a helpful answer of moderate length.", inputTokens: input, outputTokens: 12);
}, modelId);

// ── Demo 1 ────────────────────────────────────────────────────────────────────────────
async Task UsageToCostAsync()
{
    AIAgent agent = FakeLlm().AsAIAgent(name: "Agent", instructions: "You are a helpful assistant for the billing team.");
    AgentResponse response = await agent.RunAsync("Explain our refund policy for annual plans in detail.");

    UsageDetails usage = response.Usage!;
    decimal cost = Prices.Cost("gpt-4o", usage);
    Ui.Info($"input tokens:  {usage.InputTokenCount}");
    Ui.Info($"output tokens: {usage.OutputTokenCount}");
    Ui.Info($"cost: ${cost:0.000000}  (gpt-4o: ${Prices.Table["gpt-4o"].InputPerMillion}/M in, ${Prices.Table["gpt-4o"].OutputPerMillion}/M out)");
    Ui.Info("Output tokens cost ~4x input tokens, so long answers are what get expensive.");
}

// ── Demo 2 ────────────────────────────────────────────────────────────────────────────
async Task CostLedgerAsync()
{
    var ledger = new CostLedger();
    IChatClient Metered(string model) => FakeLlm(model).AsBuilder().Use(inner => new CostTrackingChatClient(inner, ledger)).Build();

    AIAgent premium = Metered("gpt-4o").AsAIAgent(name: "Premium");
    AIAgent cheap = Metered("gpt-4o-mini").AsAIAgent(name: "Cheap");

    var traffic = new (string Tenant, string User, AIAgent Agent, string Prompt)[]
    {
        ("contoso", "alice", premium, "Draft a detailed contract summary for the procurement team."),
        ("contoso", "alice", premium, "Now translate that summary to German, keeping legal terms."),
        ("contoso", "bob",   cheap,   "What time is the standup?"),
        ("fabrikam", "carol", cheap,  "Classify this ticket: printer is on fire."),
    };
    foreach (var t in traffic)
    {
        using (Caller.Set(t.Tenant, t.User)) await t.Agent.RunAsync(t.Prompt);
    }

    Ui.Info("tenant     user   model         calls  tokens   cost");
    foreach (var g in ledger.Entries.GroupBy(e => (e.Tenant, e.User, e.Model)))
        Ui.Info($"{g.Key.Tenant,-10} {g.Key.User,-6} {g.Key.Model,-12} {g.Count(),5}  {g.Sum(e => e.Tokens),6}   ${g.Sum(e => e.Cost):0.000000}");
    Ui.Info($"total: ${ledger.Entries.Sum(e => e.Cost):0.000000}. In production: write these rows to a DB / OpenTelemetry metrics, chargeback per tenant.");
}

// ── Demo 3 ────────────────────────────────────────────────────────────────────────────
async Task RequestRateLimitAsync()
{
    // One token bucket PER USER: 3 requests burst, refilled 1 per 200 ms here (per minute in real life).
    PartitionedRateLimiter<string> limiter = PartitionedRateLimiter.Create<string, string>(user =>
        RateLimitPartition.GetTokenBucketLimiter(user, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = 3,
            TokensPerPeriod = 1,
            ReplenishmentPeriod = TimeSpan.FromMilliseconds(200),
            QueueLimit = 0,                 // reject immediately instead of queueing
            AutoReplenishment = true,
        }));

    AIAgent agent = FakeLlm().AsBuilder().Use(inner => new RateLimitedChatClient(inner, limiter)).Build().AsAIAgent(name: "Agent");

    foreach (string user in new[] { "alice", "alice", "alice", "alice", "alice", "bob" })
    {
        using (Caller.Set("contoso", user))
        {
            try { await agent.RunAsync("hi"); Ui.Info($"{user,-6} → allowed"); }
            catch (RateLimitExceededException ex) { Ui.Warn($"{user,-6} → 429 rejected ({ex.Message})"); }
        }
    }
    Ui.Info("alice is throttled after her burst of 3; bob has his own bucket.");
    await Task.Delay(450);
    using (Caller.Set("contoso", "alice")) { await agent.RunAsync("hi"); Ui.Info("alice  → allowed again after the bucket refilled"); }
}

// ── Demo 4 ────────────────────────────────────────────────────────────────────────────
async Task TokenRateLimitAsync()
{
    // Providers also limit TOKENS per minute. Same bucket, but each request takes N permits.
    var tpm = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
    {
        TokenLimit = 300, TokensPerPeriod = 300, ReplenishmentPeriod = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true,
    });

    foreach (int size in new[] { 100, 400, 800, 200 })
    {
        string prompt = new('x', size);
        int needed = Tokens.Estimate(prompt) + 50;   // estimated input + reserved output
        using RateLimitLease lease = tpm.AttemptAcquire(needed);
        Ui.Info($"prompt ~{needed,3} tokens → {(lease.IsAcquired ? "sent" : "rejected (TPM budget used up this minute)")}");
    }
    Ui.Info("Estimate is chars/4. For exact counts use a tokenizer (Microsoft.ML.Tokenizers).");
}

// ── Demo 5 ────────────────────────────────────────────────────────────────────────────
async Task ConcurrencyLimitAsync()
{
    var limiter = new ConcurrencyLimiter(new ConcurrencyLimiterOptions { PermitLimit = 2, QueueLimit = 10, QueueProcessingOrder = QueueProcessingOrder.OldestFirst });
    int inFlight = 0, peak = 0;

    var slowLlm = new ScriptedChatClient(async (_, _, ct) =>
    {
        int now = Interlocked.Increment(ref inFlight);
        peak = Math.Max(peak, now);
        await Task.Delay(100, ct);
        Interlocked.Decrement(ref inFlight);
        return ScriptedChatClient.Reply("done");
    });

    AIAgent agent = slowLlm.AsBuilder().Use(inner => new RateLimitedChatClient(inner, limiter)).Build().AsAIAgent(name: "Agent");

    var sw = Stopwatch.StartNew();
    await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => agent.RunAsync("go")));
    Ui.Info($"6 requests, max {peak} in flight at once, took {sw.ElapsedMilliseconds} ms (≈3 waves × 100 ms). Excess requests queued instead of failing.");
}

// ── Demo 6 ────────────────────────────────────────────────────────────────────────────
async Task BudgetAsync()
{
    var ledger = new CostLedger();
    var budgets = new Dictionary<string, decimal> { ["contoso"] = 0.0030m };   // tiny budget so we hit it quickly

    var models = new Dictionary<string, IChatClient> { ["gpt-4o"] = FakeLlm("gpt-4o"), ["gpt-4o-mini"] = FakeLlm("gpt-4o-mini") };
    IChatClient client = new BudgetChatClient(models, preferred: "gpt-4o", cheaper: "gpt-4o-mini", budgets, ledger, Ui.Warn);
    AIAgent agent = client.AsAIAgent(name: "Agent", instructions: "Answer the user.");

    string longPrompt = string.Join(' ', Enumerable.Repeat("Please analyse the quarterly numbers carefully.", 20));
    for (int i = 1; i <= 12; i++)
    {
        using (Caller.Set("contoso", "alice"))
        {
            try
            {
                AgentResponse r = await agent.RunAsync(longPrompt);
                decimal spent = ledger.SpentBy("contoso");
                Ui.Info($"call {i,2}: model={((ChatResponse)r.RawRepresentation!).ModelId,-12} spent ${spent:0.000000} of ${budgets["contoso"]:0.0000} ({spent / budgets["contoso"]:P0})");
            }
            catch (BudgetExceededException ex) { Ui.Warn($"call {i,2}: BLOCKED — {ex.Message}"); break; }
        }
    }
}

// ══════════════════════════════════════════════════════════════════════════════════════

/// <summary>Who is calling? In ASP.NET this comes from the authenticated HttpContext.</summary>
public static class Caller
{
    private static readonly AsyncLocal<(string Tenant, string User)?> current = new();
    public static (string Tenant, string User) Current => current.Value ?? ("anonymous", "anonymous");

    public static IDisposable Set(string tenant, string user)
    {
        var previous = current.Value;
        current.Value = (tenant, user);
        return new Restore(() => current.Value = previous);
    }

    private sealed class Restore(Action undo) : IDisposable { public void Dispose() => undo(); }
}

public static class Tokens
{
    public static int Estimate(string text) => Math.Max(1, text.Length / 4);
}

public sealed record Price(decimal InputPerMillion, decimal OutputPerMillion);

public static class Prices
{
    // USD per 1M tokens (illustrative list prices; keep yours in config).
    public static readonly Dictionary<string, Price> Table = new()
    {
        ["gpt-4o"] = new(2.50m, 10.00m),
        ["gpt-4o-mini"] = new(0.15m, 0.60m),
    };

    public static decimal Cost(string model, UsageDetails? usage)
    {
        if (usage is null || !Table.TryGetValue(model, out Price? p)) return 0m;
        return (usage.InputTokenCount ?? 0) * p.InputPerMillion / 1_000_000m + (usage.OutputTokenCount ?? 0) * p.OutputPerMillion / 1_000_000m;
    }
}

public sealed record LedgerEntry(DateTimeOffset At, string Tenant, string User, string Model, long Tokens, decimal Cost);

public sealed class CostLedger
{
    private readonly ConcurrentQueue<LedgerEntry> entries = new();
    public IEnumerable<LedgerEntry> Entries => entries;
    public void Add(LedgerEntry entry) => entries.Enqueue(entry);
    public decimal SpentBy(string tenant) => entries.Where(e => e.Tenant == tenant).Sum(e => e.Cost);
}

/// <summary>Meters every model call into the ledger.</summary>
public sealed class CostTrackingChatClient(IChatClient inner, CostLedger ledger) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        ChatResponse response = await base.GetResponseAsync(messages, options, cancellationToken);
        string model = response.ModelId ?? "unknown";
        (string tenant, string user) = Caller.Current;
        ledger.Add(new LedgerEntry(DateTimeOffset.UtcNow, tenant, user, model, response.Usage?.TotalTokenCount ?? 0, Prices.Cost(model, response.Usage)));
        return response;
    }
}

public sealed class RateLimitExceededException(string message) : Exception(message);

/// <summary>Applies any RateLimiter (global or per-user) before calling the model.</summary>
public sealed class RateLimitedChatClient : DelegatingChatClient
{
    private readonly Func<CancellationToken, ValueTask<RateLimitLease>> acquire;

    public RateLimitedChatClient(IChatClient inner, RateLimiter limiter) : base(inner) =>
        acquire = ct => limiter.AcquireAsync(1, ct);

    public RateLimitedChatClient(IChatClient inner, PartitionedRateLimiter<string> limiter) : base(inner) =>
        acquire = ct => limiter.AcquireAsync($"{Caller.Current.Tenant}/{Caller.Current.User}", 1, ct);

    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        using RateLimitLease lease = await acquire(cancellationToken);
        if (!lease.IsAcquired)
        {
            string retry = lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan after) ? $"retry after {after.TotalMilliseconds:0} ms" : "limit reached";
            throw new RateLimitExceededException(retry);
        }
        return await base.GetResponseAsync(messages, options, cancellationToken);
    }
}

public sealed class BudgetExceededException(string message) : Exception(message);

/// <summary>Chooses the model by remaining budget, then meters the call.</summary>
public sealed class BudgetChatClient(
    Dictionary<string, IChatClient> models, string preferred, string cheaper,
    Dictionary<string, decimal> budgets, CostLedger ledger, Action<string> log) : IChatClient
{
    private bool downgraded;

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        (string tenant, string user) = Caller.Current;
        decimal budget = budgets.GetValueOrDefault(tenant, 0m);
        decimal spent = ledger.SpentBy(tenant);

        if (spent >= budget) throw new BudgetExceededException($"tenant '{tenant}' spent ${spent:0.000000} of ${budget:0.0000} this month");

        string model = spent >= budget * 0.8m ? cheaper : preferred;
        if (model == cheaper && !downgraded) { downgraded = true; log($"80% of budget used → switching '{tenant}' to {cheaper}"); }

        ChatResponse response = await models[model].GetResponseAsync(messages, options, cancellationToken);
        ledger.Add(new LedgerEntry(DateTimeOffset.UtcNow, tenant, user, model, response.Usage?.TotalTokenCount ?? 0, Prices.Cost(model, response.Usage)));
        return response;
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ChatResponse response = await GetResponseAsync(messages, options, cancellationToken);
        foreach (ChatResponseUpdate u in response.ToChatResponseUpdates()) yield return u;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => serviceType.IsInstanceOfType(this) ? this : null;
    public void Dispose() { }
}
