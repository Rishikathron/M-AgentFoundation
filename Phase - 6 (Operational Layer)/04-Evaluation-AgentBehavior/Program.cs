// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 6 · 04 — EVALUATION: AGENT BEHAVIOUR (tools, golden sets, custom)       ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    Testing plugins with unit tests; checking FunctionResult manually.         ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF — evaluate the agent's BEHAVIOUR, not just its text:     ║
// ║    • NLP evaluators (BLEU, F1, GLEU) — deterministic, NO model call, compare  ║
// ║      an answer to golden reference answers. Great for CI regression tests.   ║
// ║    • Custom IEvaluator — encode your own business rules (e.g. "the agent      ║
// ║      MUST call GetOrderStatus and MUST mention the order id").                ║
// ║    • ToolCallAccuracyEvaluator / TaskAdherenceEvaluator / IntentResolution — ║
// ║      LLM-as-judge for agentic behaviour (needs the tool definitions).         ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Golden dataset scored with BLEU + F1 (offline)                          ║
// ║    2. Run the agent once, then a custom deterministic evaluator on its trace  ║
// ║    3. ToolCallAccuracy (LLM-as-judge) on the same trace                       ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;
using Microsoft.Extensions.AI.Evaluation.NLP;
using Microsoft.Extensions.AI.Evaluation.Quality;

Ui.Title("Phase 6 · 04 — Evaluation: agent behaviour");

AIFunction orderTool = AIFunctionFactory.Create(Orders.GetOrderStatus);
AIAgent agent = AIClients.CreateChatClient().AsAIAgent(
    name: "OrderBot",
    instructions: "You help customers track orders. Always use GetOrderStatus. Reply in one sentence including the order id.",
    tools: [orderTool]);

const string Question = "Where is my order 7731?";
List<ChatMessage>? trace = null;     // full conversation (user + tool calls + tool results + answer)

await Ui.RunDemosAsync(
    ("Demo 1: Golden dataset with BLEU + F1 (no model calls)", GoldenSetAsync),
    ("Demo 2: Custom evaluator on the agent's trace", CustomAsync),
    ("Demo 3: ToolCallAccuracy (LLM-as-judge)", ToolCallAccuracyAsync));

async Task GoldenSetAsync()
{
    // Pretend these are answers produced by two versions of your agent for the same question.
    string[] references = ["Order 7731 has shipped and will arrive on Friday."];
    (string Version, string Answer)[] candidates =
    [
        ("v1", "Order 7731 has shipped and will arrive on Friday."),
        ("v2", "Your order 7731 shipped; expect it Friday."),
        ("v3", "I'm not sure, please contact support."),
    ];

    var bleu = new BLEUEvaluator();
    var f1 = new F1Evaluator();
    foreach (var (version, text) in candidates)
    {
        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, text));
        double b = (await bleu.EvaluateAsync(response, additionalContext: [new BLEUEvaluatorContext(references)])).Get<NumericMetric>(BLEUEvaluator.BLEUMetricName).Value ?? 0;
        double f = (await f1.EvaluateAsync(response, additionalContext: [new F1EvaluatorContext(references[0])])).Get<NumericMetric>(F1Evaluator.F1MetricName).Value ?? 0;
        Ui.Info($"{version}: BLEU={b:0.00}  F1={f:0.00}  {(f >= 0.5 ? "✅ pass" : "❌ regression")}   \"{text}\"");
    }
    Ui.Info("Use thresholds like these in CI to catch regressions when prompts/models change.");
}

async Task<List<ChatMessage>> GetTraceAsync()
{
    if (trace is null)
    {
        Ui.User(Question);
        AgentResponse response = await agent.RunAsync(Question);
        trace = [new ChatMessage(ChatRole.User, Question), .. response.Messages];
        Ui.ToolTrace(response.Messages);
        Ui.Agent(agent.Name!, response.Text);
    }
    return trace;
}

async Task CustomAsync()
{
    List<ChatMessage> messages = await GetTraceAsync();
    var response = new ChatResponse(messages.Skip(1).ToList());

    EvaluationResult result = await new OrderPolicyEvaluator().EvaluateAsync(messages.Take(1), response);
    foreach (EvaluationMetric m in result.Metrics.Values)
    {
        var b = (BooleanMetric)m;
        Ui.Info($"{m.Name,-22} {(b.Value == true ? "✅" : "❌")}  {m.Reason}");
    }
}

async Task ToolCallAccuracyAsync()
{
    List<ChatMessage> messages = await GetTraceAsync();
    var response = new ChatResponse(messages.Skip(1).ToList());

    // The judge needs to know which tools were AVAILABLE to decide if the calls were right.
    EvaluationResult result = await new ToolCallAccuracyEvaluator().EvaluateAsync(
        messages.Take(1),
        response,
        new ChatConfiguration(AIClients.CreateChatClient()
            .AsBuilder()
            .ConfigureOptions(o => o.MaxOutputTokens = null)   // reasoning model needs room to think (see lesson 03)
            .Build()),
        additionalContext: [new ToolCallAccuracyEvaluatorContext(orderTool)]);

    foreach (EvaluationMetric m in result.Metrics.Values)
    {
        string value = m is BooleanMetric b ? b.Value?.ToString() ?? "n/a" : m is NumericMetric n ? n.Value?.ToString() ?? "n/a" : "?";
        Ui.Info($"{m.Name} = {value}  {(m.Interpretation?.Failed == true ? "❌" : "✅")}");
        if (!string.IsNullOrWhiteSpace(m.Reason)) Ui.Info($"   reason: {m.Reason}");
        foreach (var d in m.Diagnostics ?? []) Ui.Warn($"   {d.Severity}: {d.Message}");
    }
}

public static class Orders
{
    [Description("Gets the shipping status of an order.")]
    public static string GetOrderStatus([Description("The order id")] string orderId) =>
        $"Order {orderId}: shipped, arriving Friday.";
}

/// <summary>
/// A deterministic, rule-based evaluator. No model call → cheap, fast and repeatable.
/// Implement IEvaluator and return any number of metrics.
/// </summary>
public sealed class OrderPolicyEvaluator : IEvaluator
{
    public const string ToolUsedMetric = "Used GetOrderStatus";
    public const string MentionsIdMetric = "Mentions order id";
    public const string ConciseMetric = "Concise (< 60 words)";

    public IReadOnlyCollection<string> EvaluationMetricNames => [ToolUsedMetric, MentionsIdMetric, ConciseMetric];

    public ValueTask<EvaluationResult> EvaluateAsync(
        IEnumerable<ChatMessage> messages, ChatResponse modelResponse,
        ChatConfiguration? chatConfiguration = null, IEnumerable<EvaluationContext>? additionalContext = null,
        CancellationToken cancellationToken = default)
    {
        var calls = modelResponse.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        string text = modelResponse.Text;
        int words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

        var toolUsed = new BooleanMetric(ToolUsedMetric, calls.Any(c => c.Name == nameof(Orders.GetOrderStatus)),
            $"tool calls: [{string.Join(", ", calls.Select(c => c.Name))}]");
        var mentionsId = new BooleanMetric(MentionsIdMetric, text.Contains("7731"), "answer must contain '7731'");
        var concise = new BooleanMetric(ConciseMetric, words < 60, $"{words} words");

        foreach (BooleanMetric m in new[] { toolUsed, mentionsId, concise })
            m.Interpretation = new EvaluationMetricInterpretation(
                m.Value == true ? EvaluationRating.Good : EvaluationRating.Unacceptable, failed: m.Value != true);

        return ValueTask.FromResult(new EvaluationResult(toolUsed, mentionsId, concise));
    }
}
