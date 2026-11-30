// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 6 · 07 — RELIABILITY: timeouts, retries, circuit breakers, fallback     ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHY                                                                         ║
// ║    LLM APIs fail ALL THE TIME: 429 rate limits, 5xx overloads, slow answers. ║
// ║    A production agent must degrade gracefully instead of throwing at users.  ║
// ║                                                                              ║
// ║  WHERE IT GOES IN MAF                                                         ║
// ║    Around the IChatClient (a DelegatingChatClient). Every agent, tool loop   ║
// ║    and workflow built on that client inherits the behaviour.                 ║
// ║                                                                              ║
// ║  DEMOS (easy → production)                                                   ║
// ║    1. Timeout            – CancellationToken with a deadline                 ║
// ║    2. Retry by hand      – exponential backoff + jitter + Retry-After        ║
// ║    3. Polly pipeline     – the same with the industry-standard library       ║
// ║    4. Circuit breaker    – stop hammering a provider that is down           ║
// ║    5. Model fallback     – primary model fails → answer from a backup model  ║
// ║    6. All together       – the pipeline real teams ship                      ║
// ║                                                                              ║
// ║  The "unreliable LLM" is a ScriptedChatClient that fails on purpose.         ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ClientModel;
using System.Diagnostics;
using System.Net;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;

Ui.Title("Phase 6 · 07 — Reliability");

await Ui.RunDemosAsync(
    ("Demo 1: Timeout", TimeoutAsync),
    ("Demo 2: Retry written by hand (backoff + jitter + Retry-After)", HandWrittenRetryAsync),
    ("Demo 3: The same with a Polly resilience pipeline", PollyRetryAsync),
    ("Demo 4: Circuit breaker", CircuitBreakerAsync),
    ("Demo 5: Fallback to another model", FallbackAsync),
    ("Demo 6: Production pipeline on an agent", FullPipelineAsync));

// ── Demo 1 ────────────────────────────────────────────────────────────────────────────
// Never wait forever. The token flows through the agent into the HTTP call.
async Task TimeoutAsync()
{
    var slowLlm = new ScriptedChatClient(async (_, _, ct) =>
    {
        await Task.Delay(TimeSpan.FromSeconds(10), ct);   // a stuck provider
        return ScriptedChatClient.Reply("too late");
    });
    AIAgent agent = slowLlm.AsAIAgent(name: "Slow");

    using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
    var sw = Stopwatch.StartNew();
    try
    {
        await agent.RunAsync("Hello?", cancellationToken: cts.Token);
    }
    catch (OperationCanceledException)
    {
        Ui.Warn($"gave up after {sw.ElapsedMilliseconds} ms instead of hanging for 10 s");
    }
}

// ── Demo 2 ────────────────────────────────────────────────────────────────────────────
// Understand the algorithm before using a library.
async Task HandWrittenRetryAsync()
{
    var flaky = Flaky.FailFirst(2, attempt => attempt == 1
        ? new RateLimitedException(TimeSpan.FromMilliseconds(250))   // 429 with Retry-After
        : new HttpRequestException("503 overloaded", null, HttpStatusCode.ServiceUnavailable));

    IChatClient client = new SimpleRetryChatClient(flaky, maxAttempts: 4, baseDelay: TimeSpan.FromMilliseconds(100), log: Ui.Info);
    AIAgent agent = client.AsAIAgent(name: "Agent");

    Ui.Agent("Agent", (await agent.RunAsync("Hi")).Text);
    Ui.Info($"provider was called {flaky.CallCount} times");
}

// ── Demo 3 ────────────────────────────────────────────────────────────────────────────
// Polly does the same with less code, plus metrics/telemetry hooks.
async Task PollyRetryAsync()
{
    var flaky = Flaky.FailFirst(2, _ => new HttpRequestException("502 bad gateway", null, HttpStatusCode.BadGateway));

    ResiliencePipeline pipeline = new ResiliencePipelineBuilder()
        .AddRetry(Resilience.RetryOptions(maxAttempts: 3, log: Ui.Info))
        .AddTimeout(TimeSpan.FromSeconds(5))   // per attempt
        .Build();

    AIAgent agent = new ResilientChatClient(flaky, pipeline).AsAIAgent(name: "Agent");
    Ui.Agent("Agent", (await agent.RunAsync("Hi")).Text);
    Ui.Info($"provider was called {flaky.CallCount} times");
}

// ── Demo 4 ────────────────────────────────────────────────────────────────────────────
// When the provider is DOWN, retrying makes it worse. A breaker fails fast for a while.
async Task CircuitBreakerAsync()
{
    var down = Flaky.FailFirst(int.MaxValue, _ => new HttpRequestException("500 internal error", null, HttpStatusCode.InternalServerError));

    ResiliencePipeline pipeline = new ResiliencePipelineBuilder()
        .AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            ShouldHandle = new PredicateBuilder().Handle<Exception>(Resilience.IsTransient),
            FailureRatio = 0.5,                    // open when ≥50% of calls fail…
            MinimumThroughput = 3,                 // …after at least 3 calls…
            SamplingDuration = TimeSpan.FromSeconds(30),
            BreakDuration = TimeSpan.FromSeconds(2), // …and stay open for 2 s
            OnOpened = _ => { Ui.Warn("circuit OPENED — calls now fail fast"); return default; },
        })
        .Build();

    AIAgent agent = new ResilientChatClient(down, pipeline).AsAIAgent(name: "Agent");

    for (int i = 1; i <= 6; i++)
    {
        var sw = Stopwatch.StartNew();
        try { await agent.RunAsync("Hi"); }
        catch (BrokenCircuitException) { Ui.Info($"call {i}: rejected by breaker in {sw.ElapsedMilliseconds} ms (provider NOT called)"); continue; }
        catch (HttpRequestException ex) { Ui.Info($"call {i}: provider error {(int?)ex.StatusCode}"); }
    }
    Ui.Info($"provider received {down.CallCount} calls out of 6");
}

// ── Demo 5 ────────────────────────────────────────────────────────────────────────────
async Task FallbackAsync()
{
    var primary = Flaky.FailFirst(int.MaxValue, _ => new RateLimitedException(TimeSpan.FromMinutes(1)), modelId: AIClients.Config.Model);
    var backup = new ScriptedChatClient((_, _) => ScriptedChatClient.Reply("Answer from the backup model."), AIClients.Config.FallbackModel);

    AIAgent agent = new FallbackChatClient(primary, backup, Ui.Warn).AsAIAgent(name: "Agent");
    AgentResponse response = await agent.RunAsync("Hi");
    Ui.Agent("Agent", $"{response.Text}  (model: {response.RawRepresentation switch { ChatResponse c => c.ModelId, _ => "?" }})");
}

// ── Demo 6 ────────────────────────────────────────────────────────────────────────────
// Outer → inner:  fallback( timeout-total( retry( breaker( timeout-per-attempt( primary )))))
async Task FullPipelineAsync()
{
    var primary = Flaky.FailFirst(int.MaxValue, _ => new HttpRequestException("503 overloaded", null, HttpStatusCode.ServiceUnavailable), modelId: AIClients.Config.Model);
    var backup = new ScriptedChatClient((_, _) => ScriptedChatClient.Reply("Paris (served by the backup model)."), AIClients.Config.FallbackModel);

    IChatClient reliable = Resilience.BuildProductionClient(primary, backup);
    AIAgent agent = reliable.AsAIAgent(name: "Geo", instructions: "Answer briefly.");

    var sw = Stopwatch.StartNew();
    Ui.User("Capital of France?");
    Ui.Agent("Geo", (await agent.RunAsync("Capital of France?")).Text);
    Ui.Info($"primary attempts: {primary.CallCount}, backup calls: {backup.CallCount}, total {sw.ElapsedMilliseconds} ms — the user never saw an error");
    Ui.Info("Note: the OpenAI SDK retries 429/5xx by itself (3 times). Disable one layer or you multiply retries.");
}

// ══════════════════════════════════════════════════════════════════════════════════════

/// <summary>A provider-style 429 that carries the server's Retry-After value.</summary>
public sealed class RateLimitedException(TimeSpan retryAfter)
    : HttpRequestException($"429 Too Many Requests (retry after {retryAfter.TotalMilliseconds} ms)", null, HttpStatusCode.TooManyRequests)
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

/// <summary>Builds fake LLMs that fail a chosen number of times.</summary>
public static class Flaky
{
    public static ScriptedChatClient FailFirst(int failures, Func<int, Exception> error, string modelId = "flaky-model")
    {
        int attempt = 0;
        return new ScriptedChatClient((_, _) =>
        {
            int n = Interlocked.Increment(ref attempt);
            if (n <= failures) throw error(n);
            return ScriptedChatClient.Reply($"OK on attempt {n}.");
        }, modelId);
    }
}

public static class Resilience
{
    /// <summary>Which errors are worth retrying? 429, 5xx, timeouts. NOT 400/401/403 (retrying won't help).</summary>
    public static bool IsTransient(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: { } s } => s == HttpStatusCode.TooManyRequests || (int)s >= 500,
        ClientResultException c => c.Status == 429 || c.Status >= 500,   // what the real OpenAI SDK throws
        TimeoutRejectedException or TimeoutException => true,
        _ => false,
    };

    public static TimeSpan? RetryAfter(Exception? ex) => ex switch
    {
        RateLimitedException r => r.RetryAfter,
        ClientResultException c when c.GetRawResponse()?.Headers.TryGetValue("Retry-After", out string? v) == true
                                     && int.TryParse(v, out int seconds) => TimeSpan.FromSeconds(seconds),
        _ => null,
    };

    public static RetryStrategyOptions RetryOptions(int maxAttempts, Action<string> log) => new()
    {
        ShouldHandle = new PredicateBuilder().Handle<Exception>(IsTransient),
        MaxRetryAttempts = maxAttempts,
        BackoffType = DelayBackoffType.Exponential,
        UseJitter = true,
        Delay = TimeSpan.FromMilliseconds(100),
        // Respect the server: if it says "retry after X", wait X (null = use backoff).
        DelayGenerator = args => ValueTask.FromResult(RetryAfter(args.Outcome.Exception)),
        OnRetry = args => { log($"retry #{args.AttemptNumber + 1} in {args.RetryDelay.TotalMilliseconds:0} ms after: {args.Outcome.Exception?.Message}"); return default; },
    };

    public static IChatClient BuildProductionClient(IChatClient primary, IChatClient backup)
    {
        ResiliencePipeline pipeline = new ResiliencePipelineBuilder()
            .AddTimeout(TimeSpan.FromSeconds(30))                       // whole operation
            .AddRetry(RetryOptions(maxAttempts: 2, log: Ui.Info))
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<Exception>(IsTransient),
                MinimumThroughput = 5,
                BreakDuration = TimeSpan.FromSeconds(30),
            })
            .AddTimeout(TimeSpan.FromSeconds(10))                       // each attempt
            .Build();

        return new FallbackChatClient(new ResilientChatClient(primary, pipeline), backup, Ui.Warn);
    }
}

/// <summary>Demo 2: retry loop written by hand so the algorithm is visible.</summary>
public sealed class SimpleRetryChatClient(IChatClient inner, int maxAttempts, TimeSpan baseDelay, Action<string> log) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await base.GetResponseAsync(messages, options, cancellationToken);
            }
            catch (Exception ex) when (attempt < maxAttempts && Resilience.IsTransient(ex))
            {
                // exponential: 100, 200, 400… ms  + random jitter so 1000 clients don't retry in lock-step
                TimeSpan backoff = baseDelay * Math.Pow(2, attempt - 1) + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 50));
                TimeSpan delay = Resilience.RetryAfter(ex) ?? backoff;
                log($"attempt {attempt} failed ({ex.Message}) → waiting {delay.TotalMilliseconds:0} ms{(Resilience.RetryAfter(ex) is null ? "" : " (server's Retry-After)")}");
                await Task.Delay(delay, cancellationToken);
            }
        }
    }
}

/// <summary>Runs every model call through a Polly pipeline.</summary>
public sealed class ResilientChatClient(IChatClient inner, ResiliencePipeline pipeline) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        List<ChatMessage> snapshot = [.. messages];
        return await pipeline.ExecuteAsync(async ct => await base.GetResponseAsync(snapshot, options, ct), cancellationToken);
    }
    // Streaming is passed through unchanged: once tokens reach the user you cannot transparently retry.
}

/// <summary>If the primary model fails with a transient error, ask the backup model instead.</summary>
public sealed class FallbackChatClient(IChatClient primary, IChatClient backup, Action<string> log) : DelegatingChatClient(primary)
{
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        List<ChatMessage> snapshot = [.. messages];
        try
        {
            return await base.GetResponseAsync(snapshot, options, cancellationToken);
        }
        catch (Exception ex) when (Resilience.IsTransient(ex) || ex is BrokenCircuitException)
        {
            log($"primary failed ({ex.GetType().Name}: {ex.Message}) → falling back to backup model");
            ChatOptions? backupOptions = options?.Clone();
            if (backupOptions is not null) backupOptions.ModelId = null;   // let the backup use its own model
            return await backup.GetResponseAsync(snapshot, backupOptions, cancellationToken);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) backup.Dispose();
        base.Dispose(disposing);
    }
}
