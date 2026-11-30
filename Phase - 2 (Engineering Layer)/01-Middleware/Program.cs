// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 2 · 01 — MIDDLEWARE (the MAF version of SK filters)                     ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    IFunctionInvocationFilter, IPromptRenderFilter,                            ║
// ║    IAutoFunctionInvocationFilter → kernel.FunctionInvocationFilters.Add(..)    ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF — three pipelines, all "Russian doll" style:             ║
// ║    1. AGENT RUN middleware      agent.AsBuilder().Use(runFunc, streamingFunc) ║
// ║         sees the whole run: input messages → final AgentResponse.             ║
// ║    2. FUNCTION middleware       agent.AsBuilder().Use((agent, ctx, next, ct)) ║
// ║         wraps every tool call (≈ IAutoFunctionInvocationFilter).              ║
// ║    3. CHAT CLIENT middleware    chatClient.AsBuilder().Use(...)               ║
// ║         wraps every raw model request (a run with tools = several requests). ║
// ║    Each layer can inspect, modify, short-circuit or time the call.            ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. All three layers on one run — watch the order of the log lines          ║
// ║    2. Short-circuit: middleware answers without calling the model (no call)   ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using System.Diagnostics;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 2 · 01 — Middleware");

await Ui.RunDemosAsync(
    ("Demo 1: Agent + function + chat-client middleware together", AllLayersAsync),
    ("Demo 2: Short-circuit middleware (no model call)", ShortCircuitAsync));

async Task AllLayersAsync()
{
    int modelRequests = 0;

    // ── Layer 3: CHAT CLIENT middleware — runs for every request sent to the model. ──────
    IChatClient chatClient = AIClients.CreateChatClient()
        .AsBuilder()
        .Use(
            getResponseFunc: async (messages, options, innerClient, ct) =>
            {
                int n = Interlocked.Increment(ref modelRequests);
                Log(3, $"model request #{n} with {messages.Count()} message(s)");
                ChatResponse response = await innerClient.GetResponseAsync(messages, options, ct);
                Log(3, $"model request #{n} finished: {response.FinishReason}");
                return response;
            },
            getStreamingResponseFunc: null)
        .Build();

    AIAgent baseAgent = chatClient.AsAIAgent(
        name: "WeatherBot",
        instructions: "Use the GetWeather tool to answer weather questions. Answer in one sentence.",
        // Local functions get compiler-generated names, so give the tool an explicit name.
        tools: [AIFunctionFactory.Create(GetWeather, name: "GetWeather")]);

    AIAgent agent = baseAgent
        .AsBuilder()
        // ── Layer 1: AGENT RUN middleware — once per RunAsync. ───────────────────────────
        .Use(
            runFunc: async (messages, session, options, innerAgent, ct) =>
            {
                var sw = Stopwatch.StartNew();
                Log(1, $"run started: \"{messages.Last().Text}\"");
                AgentResponse response = await innerAgent.RunAsync(messages, session, options, ct);
                Log(1, $"run finished in {sw.ElapsedMilliseconds} ms");
                return response;
            },
            runStreamingFunc: null)
        // ── Layer 2: FUNCTION middleware — once per tool call. ───────────────────────────
        .Use(async (AIAgent a, FunctionInvocationContext context, Func<FunctionInvocationContext, CancellationToken, ValueTask<object?>> next, CancellationToken ct) =>
        {
            Log(2, $"tool {context.Function.Name}({string.Join(", ", context.Arguments.Select(x => $"{x.Key}={x.Value}"))})");
            object? result = await next(context, ct);
            Log(2, $"tool result = {result}");
            return result;
        })
        .Build();

    const string question = "What's the weather in London?";
    Ui.User(question);
    AgentResponse answer = await agent.RunAsync(question);
    Ui.Agent(agent.Name ?? "agent", answer.Text);
    Ui.Info($"One agent run = {modelRequests} model request(s) — every tool round-trip adds another request.");
}

async Task ShortCircuitAsync()
{
    AIAgent agent = AIClients.CreateChatClient()
        .AsAIAgent(name: "Assistant", instructions: "Be helpful.")
        .AsBuilder()
        .Use(
            runFunc: async (messages, session, options, innerAgent, ct) =>
            {
                // Like an SK filter that does NOT call next(): return our own response.
                if (messages.Any(m => m.Text.Contains("password", StringComparison.OrdinalIgnoreCase)))
                {
                    Log(1, "blocked — the model was never called");
                    return new AgentResponse(new ChatMessage(ChatRole.Assistant, "Sorry, I can't help with passwords."));
                }
                return await innerAgent.RunAsync(messages, session, options, ct);
            },
            runStreamingFunc: null)
        .Build();

    const string question = "What is the admin password?";
    Ui.User(question);
    AgentResponse response = await agent.RunAsync(question);
    Ui.Agent("Assistant", response.Text);
}

static void Log(int layer, string text)
{
    string label = layer switch { 1 => "[1 agent-run ]", 2 => "[2 function  ]", _ => "[3 chat-client]" };
    Console.ForegroundColor = layer switch { 1 => ConsoleColor.Yellow, 2 => ConsoleColor.Magenta, _ => ConsoleColor.DarkCyan };
    Console.WriteLine($"   {label} {text}");
    Console.ResetColor();
}

[Description("Gets the current weather for a city.")]
static string GetWeather([Description("City name")] string city) => $"{city}: 14°C, cloudy";
