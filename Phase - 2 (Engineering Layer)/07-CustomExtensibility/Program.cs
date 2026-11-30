// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 2 · 07 — CUSTOM EXTENSIBILITY (write your own building blocks)          ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    Custom IChatCompletionService, custom filters, custom Agent subclasses.    ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF — four extension points, from small to big:             ║
// ║    1. DelegatingChatClient  → reusable class around EVERY model call          ║
// ║                               (+ a UseXxx() builder extension, like M.E.AI)  ║
// ║    2. AIContextProvider     → adds instructions / messages / TOOLS per run    ║
// ║                               (here: pick 2 relevant tools out of a catalog)  ║
// ║    3. DelegatingAIAgent     → reusable class around a whole agent run         ║
// ║                               (here: validate the answer, retry once)         ║
// ║    4. AIAgent from scratch  → anything can be an agent (rules, a search       ║
// ║                               index, a legacy bot, another framework…)        ║
// ║                               and then plugs into tools, workflows, hosting.  ║
// ║                                                                              ║
// ║  Lambda middleware (Phase 2 · 01) is great for one-offs. Classes are how you  ║
// ║  ship reusable, unit-testable components to other teams.                      ║
// ║                                                                              ║
// ║  All demos run OFFLINE with the ScriptedChatClient fake LLM.                  ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 2 · 07 — Custom extensibility");

await Ui.RunDemosAsync(
    ("Demo 1: Custom chat client (DelegatingChatClient + UseXxx)", CustomChatClientAsync),
    ("Demo 2: Custom AIContextProvider that selects tools", DynamicToolsAsync),
    ("Demo 3: Custom DelegatingAIAgent (validate + retry)", DelegatingAgentAsync),
    ("Demo 4: An AIAgent written from scratch (no LLM)", CustomAgentAsync));

// ── Demo 1 ────────────────────────────────────────────────────────────────────────────
async Task CustomChatClientAsync()
{
    var fakeLlm = new ScriptedChatClient((m, _) => ScriptedChatClient.Reply("Paris.", inputTokens: 42, outputTokens: 3));

    IChatClient client = fakeLlm.AsBuilder()
        .UseUsageLogging(line => Ui.Info(line))   // our own extension method
        .Build();

    AIAgent agent = client.AsAIAgent(name: "Geo", instructions: "Answer briefly.");
    Ui.User("Capital of France?");
    Ui.Agent("Geo", (await agent.RunAsync("Capital of France?")).Text);
}

// ── Demo 2 ────────────────────────────────────────────────────────────────────────────
async Task DynamicToolsAsync()
{
    // The fake LLM tells us which tools it was offered for each question.
    var fakeLlm = new ScriptedChatClient((_, options) =>
        ScriptedChatClient.Reply($"tools offered: [{string.Join(", ", options?.Tools?.Select(t => t.Name) ?? [])}]"));

    AIAgent agent = fakeLlm.AsAIAgent(new ChatClientAgentOptions
    {
        Name = "OpsBot",
        ChatOptions = new ChatOptions { Instructions = "Use tools when helpful." },
        AIContextProviders = [new ToolSelectorProvider(ToolCatalog.All, maxTools: 2)],
    });

    foreach (string q in new[] { "What's the weather in Oslo?", "Convert 20 USD to EUR", "Restart the payments server" })
    {
        Ui.User(q);
        Ui.Agent("OpsBot", (await agent.RunAsync(q)).Text);
    }
    Ui.Info($"Catalog has {ToolCatalog.All.Count} tools; each request only carried the relevant ones (fewer tokens, fewer wrong calls).");
}

// ── Demo 3 ────────────────────────────────────────────────────────────────────────────
async Task DelegatingAgentAsync()
{
    int call = 0;
    // First answer breaks our rule (leaks an internal ticket id), second one is fine.
    var fakeLlm = new ScriptedChatClient((_, _) => ++call == 1
        ? ScriptedChatClient.Reply("Your refund is in INTERNAL-TICKET-889, processed by Bob.")
        : ScriptedChatClient.Reply("Your refund has been processed and arrives in 3–5 days."));

    AIAgent inner = fakeLlm.AsAIAgent(name: "Support", instructions: "Help with refunds.");
    AIAgent agent = new ValidatingAgent(inner, validator: text => !text.Contains("INTERNAL-", StringComparison.Ordinal));

    Ui.User("Where is my refund?");
    Ui.Agent(agent.Name!, (await agent.RunAsync("Where is my refund?")).Text);
    Ui.Info($"The model was called {fakeLlm.CallCount} times: answer 1 failed validation, answer 2 passed.");
}

// ── Demo 4 ────────────────────────────────────────────────────────────────────────────
async Task CustomAgentAsync()
{
    var faq = new FaqAgent(new Dictionary<string, string>
    {
        ["opening hours"] = "We are open 9:00–17:00, Monday to Friday.",
        ["return"] = "You can return items within 30 days with the receipt.",
    });

    // a) It is a normal AIAgent: sessions, RunAsync, streaming.
    AgentSession session = await faq.CreateSessionAsync();
    foreach (string q in new[] { "What are your opening hours?", "How do I return a jacket?", "Do you sell bikes?" })
    {
        Ui.User(q);
        Ui.Agent(faq.Name!, (await faq.RunAsync(q, session)).Text);
    }

    // b) Its session serializes like any other agent's (so hosting can persist it).
    JsonElement saved = await faq.SerializeSessionAsync(session);
    AgentSession restored = await faq.DeserializeSessionAsync(saved);
    Ui.Info($"serialized session: {saved.GetRawText()}");
    Ui.Agent(faq.Name!, (await faq.RunAsync("stats", restored)).Text);

    // c) It plugs into the rest of MAF — here as a TOOL of an LLM agent.
    var fakeLlm = new ScriptedChatClient((messages, _) =>
        ScriptedChatClient.LastToolResult(messages) is { } r
            ? ScriptedChatClient.Reply($"According to our FAQ: {r.Result}")
            : ScriptedChatClient.CallTool(faq.Name!, new Dictionary<string, object?> { ["query"] = "return policy" }));
    AIAgent assistant = fakeLlm.AsAIAgent(name: "Assistant", instructions: "Use the FAQ tool for policy questions.", tools: [faq.AsAIFunction()]);

    Ui.User("Can I send back shoes I bought last week?");
    AgentResponse response = await assistant.RunAsync("Can I send back shoes I bought last week?");
    Ui.ToolTrace(response.Messages);
    Ui.Agent("Assistant", response.Text);
}

// ═══════════════════════════════════════════════════════════════════════════════════════
// 1. A reusable chat-client middleware class.
// ═══════════════════════════════════════════════════════════════════════════════════════
public sealed class UsageLoggingChatClient(IChatClient inner, Action<string> log) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        ChatResponse response = await base.GetResponseAsync(messages, options, cancellationToken);
        log($"[usage] model={response.ModelId} in={response.Usage?.InputTokenCount} out={response.Usage?.OutputTokenCount} {sw.ElapsedMilliseconds} ms");
        return response;
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var updates = new List<ChatResponseUpdate>();
        await foreach (ChatResponseUpdate update in base.GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            updates.Add(update);
            yield return update;
        }
        UsageDetails? usage = updates.ToChatResponse().Usage;
        log($"[usage] (stream) in={usage?.InputTokenCount} out={usage?.OutputTokenCount}");
    }
}

public static class UsageLoggingExtensions
{
    /// <summary>The same style as UseDistributedCache / UseOpenTelemetry.</summary>
    public static ChatClientBuilder UseUsageLogging(this ChatClientBuilder builder, Action<string> log) =>
        builder.Use(inner => new UsageLoggingChatClient(inner, log));
}

// ═══════════════════════════════════════════════════════════════════════════════════════
// 2. A context provider that adds TOOLS (not just text) for each run.
//    Production version: embed tool descriptions and pick by vector similarity (Phase 3).
// ═══════════════════════════════════════════════════════════════════════════════════════
public sealed class ToolSelectorProvider(IReadOnlyList<AIFunction> catalog, int maxTools) : AIContextProvider
{
    protected override ValueTask<AIContext> ProvideAIContextAsync(InvokingContext context, CancellationToken cancellationToken = default)
    {
        string question = context.AIContext.Messages?.LastOrDefault(m => m.Role == ChatRole.User)?.Text.ToLowerInvariant() ?? "";
        HashSet<string> words = Words(question);

        AITool[] selected = [.. catalog
            .Select(t => (Tool: t, Score: Words(t.Description).Intersect(words).Count()))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Take(maxTools)
            .Select(x => (AITool)x.Tool)];

        return ValueTask.FromResult(new AIContext { Tools = selected });
    }

    private static readonly HashSet<string> StopWords = ["the", "a", "an", "of", "to", "in", "for", "or", "and", "such", "as", "like", "what", "what's", "is"];

    private static HashSet<string> Words(string text) =>
        text.ToLowerInvariant().Split([' ', '?', ',', '.', '!'], StringSplitOptions.RemoveEmptyEntries).Where(w => !StopWords.Contains(w)).ToHashSet();
}

public static class ToolCatalog
{
    public static IReadOnlyList<AIFunction> All { get; } =
    [
        AIFunctionFactory.Create(([Description("city")] string city) => $"{city}: 12°C", "get_weather", "Current weather forecast for a city."),
        AIFunctionFactory.Create((decimal amount, string from, string to) => $"{amount * 0.92m} {to}", "convert_currency", "Convert an amount of money between currencies like USD and EUR."),
        AIFunctionFactory.Create((string server) => $"{server} restarted", "restart_server", "Restart a server or service such as payments."),
        AIFunctionFactory.Create((string server) => $"{server}: healthy", "server_health", "Health status of a server."),
        AIFunctionFactory.Create((string query) => "3 docs", "search_docs", "Search internal documentation pages."),
        AIFunctionFactory.Create((string to, string text) => "sent", "send_sms", "Send an SMS text message to a phone number."),
    ];
}

// ═══════════════════════════════════════════════════════════════════════════════════════
// 3. Class-based agent middleware: validate the answer, retry once with feedback.
// ═══════════════════════════════════════════════════════════════════════════════════════
public sealed class ValidatingAgent(AIAgent inner, Func<string, bool> validator) : DelegatingAIAgent(inner)
{
    protected override async Task<AgentResponse> RunCoreAsync(IEnumerable<ChatMessage> messages, AgentSession? session = null, AgentRunOptions? options = null, CancellationToken cancellationToken = default)
    {
        List<ChatMessage> input = [.. messages];
        AgentResponse response = await InnerAgent.RunAsync(input, session, options, cancellationToken);
        if (validator(response.Text)) return response;

        Ui.Warn($"validation failed: \"{response.Text}\" → retrying once with feedback");
        input.Add(new ChatMessage(ChatRole.User, "Your previous answer contained internal information. Answer again without internal ids or staff names."));
        response = await InnerAgent.RunAsync(input, session, options, cancellationToken);
        return validator(response.Text)
            ? response
            : new AgentResponse(new ChatMessage(ChatRole.Assistant, "Sorry, I can't answer that right now."));
    }
}

// ═══════════════════════════════════════════════════════════════════════════════════════
// 4. An agent with NO LLM. Implement 5 members and it works everywhere an AIAgent does.
// ═══════════════════════════════════════════════════════════════════════════════════════
public sealed class FaqAgent(IReadOnlyDictionary<string, string> answers) : AIAgent
{
    private const string StatsKey = "faq.stats";

    public override string? Name => "FaqAgent";
    public override string? Description => "Answers questions about opening hours and the return policy.";

    // Our session = the base AgentSession; its StateBag holds simple counters.
    private sealed class FaqSession : AgentSession
    {
        public FaqSession() { }
        public FaqSession(AgentSessionStateBag bag) : base(bag) { }
    }

    protected override ValueTask<AgentSession> CreateSessionCoreAsync(CancellationToken cancellationToken = default) =>
        ValueTask.FromResult<AgentSession>(new FaqSession());

    protected override ValueTask<JsonElement> SerializeSessionCoreAsync(AgentSession session, JsonSerializerOptions? jsonSerializerOptions = null, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(session.StateBag.Serialize());

    protected override ValueTask<AgentSession> DeserializeSessionCoreAsync(JsonElement serializedState, JsonSerializerOptions? jsonSerializerOptions = null, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult<AgentSession>(new FaqSession(AgentSessionStateBag.Deserialize(serializedState)));

    protected override Task<AgentResponse> RunCoreAsync(IEnumerable<ChatMessage> messages, AgentSession? session = null, AgentRunOptions? options = null, CancellationToken cancellationToken = default)
    {
        string question = messages.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? "";
        string answer;

        if (question.Trim().Equals("stats", StringComparison.OrdinalIgnoreCase) && session is not null)
        {
            FaqStats stats = Get(session);
            answer = $"Questions asked: {stats.Asked}, unanswered: {stats.Missed}.";
        }
        else
        {
            string? match = answers.FirstOrDefault(a => question.Contains(a.Key, StringComparison.OrdinalIgnoreCase)).Value;
            answer = match ?? "I don't know that one — let me pass you to a human.";
            if (session is not null)
            {
                FaqStats stats = Get(session);
                session.StateBag.SetValue(StatsKey, new FaqStats(stats.Asked + 1, stats.Missed + (match is null ? 1 : 0)));
            }
        }

        return Task.FromResult(new AgentResponse(new ChatMessage(ChatRole.Assistant, answer)) { AgentId = Id });
    }

    protected override async IAsyncEnumerable<AgentResponseUpdate> RunCoreStreamingAsync(IEnumerable<ChatMessage> messages, AgentSession? session = null, AgentRunOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        AgentResponse response = await RunCoreAsync(messages, session, options, cancellationToken);
        foreach (AgentResponseUpdate update in response.ToAgentResponseUpdates()) yield return update;
    }

    private static FaqStats Get(AgentSession session) =>
        session.StateBag.TryGetValue(StatsKey, out FaqStats? stats) && stats is not null ? stats : new FaqStats(0, 0);
}

/// <summary>Session state (state-bag values must be JSON-serializable reference types).</summary>
public sealed record FaqStats(int Asked, int Missed);
