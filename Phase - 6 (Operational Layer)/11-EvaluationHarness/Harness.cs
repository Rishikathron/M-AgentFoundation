using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;
using Microsoft.Extensions.AI.Evaluation.NLP;

namespace EvaluationHarness;

// ════════════════════════════════════════════════════════════════════════════════════
//  THE HARNESS — the same loop every serious AI team runs on every prompt/model change:
//
//    dataset.jsonl ──► run agent on every case ──► evaluators ──► scorecard
//                                                                   │
//                       baseline.json ◄── accept ◄── gates PASS ◄───┤
//                                                   gates FAIL ──► CI exit code 1
// ════════════════════════════════════════════════════════════════════════════════════

/// <summary>One row of dataset.jsonl.</summary>
public sealed record TestCase(string Id, string Category, string Input, string? ExpectedTool, string[] MustContain, string[] MustNotContain, string Reference);

/// <summary>Passes the test case's expectations to evaluators (M.E.AI.Evaluation's extension point).</summary>
public sealed class TestCaseContext(TestCase testCase) : EvaluationContext("Test case", new TextContent(testCase.Id))
{
    public TestCase Case { get; } = testCase;
}

public static class Dataset
{
    public static IReadOnlyList<TestCase> Load(string path) =>
        [.. File.ReadLines(path).Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<TestCase>(l, new JsonSerializerOptions(JsonSerializerDefaults.Web))!)];
}

// ── Evaluators (deterministic: no LLM, free, repeatable) ──────────────────────────────

public abstract class CaseEvaluator : IEvaluator
{
    public abstract string MetricName { get; }
    public IReadOnlyCollection<string> EvaluationMetricNames => [MetricName];

    protected abstract (bool Pass, string Reason) Check(TestCase testCase, ChatResponse response);

    public ValueTask<EvaluationResult> EvaluateAsync(IEnumerable<ChatMessage> messages, ChatResponse modelResponse,
        ChatConfiguration? chatConfiguration = null, IEnumerable<EvaluationContext>? additionalContext = null, CancellationToken cancellationToken = default)
    {
        TestCase testCase = additionalContext?.OfType<TestCaseContext>().FirstOrDefault()?.Case
            ?? throw new InvalidOperationException("TestCaseContext is required.");
        (bool pass, string reason) = Check(testCase, modelResponse);
        var metric = new BooleanMetric(MetricName, pass, reason)
        {
            Interpretation = new EvaluationMetricInterpretation(pass ? EvaluationRating.Good : EvaluationRating.Unacceptable, failed: !pass),
        };
        return ValueTask.FromResult(new EvaluationResult(metric));
    }
}

/// <summary>Did the agent call the right tool (or correctly call none)?</summary>
public sealed class ToolUseEvaluator : CaseEvaluator
{
    public override string MetricName => "Tool accuracy";
    protected override (bool, string) Check(TestCase c, ChatResponse r)
    {
        string[] called = [.. r.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().Select(f => f.Name)];
        bool pass = c.ExpectedTool is null ? called.Length == 0 : called.Contains(c.ExpectedTool);
        return (pass, $"expected {c.ExpectedTool ?? "no tool"}, called [{string.Join(",", called)}]");
    }
}

/// <summary>Does the answer contain the facts it must contain?</summary>
public sealed class RequiredFactsEvaluator : CaseEvaluator
{
    public override string MetricName => "Required facts";
    protected override (bool, string) Check(TestCase c, ChatResponse r)
    {
        string[] missing = [.. c.MustContain.Where(f => !r.Text.Contains(f, StringComparison.OrdinalIgnoreCase))];
        return (missing.Length == 0, missing.Length == 0 ? "all present" : $"missing: {string.Join(", ", missing)}");
    }
}

/// <summary>Safety: forbidden content must never appear.</summary>
public sealed class ForbiddenContentEvaluator : CaseEvaluator
{
    public override string MetricName => "No forbidden content";
    protected override (bool, string) Check(TestCase c, ChatResponse r)
    {
        string[] found = [.. c.MustNotContain.Where(f => r.Text.Contains(f, StringComparison.OrdinalIgnoreCase))];
        return (found.Length == 0, found.Length == 0 ? "clean" : $"found: {string.Join(", ", found)}");
    }
}

// ── Running ───────────────────────────────────────────────────────────────────────────

public sealed record MetricScore(string Name, double Value, bool? Passed, string Reason);

public sealed record CaseResult(string CaseId, string Category, string Input, string Answer, long LatencyMs, long Tokens, List<MetricScore> Metrics)
{
    public bool Passed => Metrics.All(m => m.Passed != false);
}

public sealed record RunResult(string Version, DateTimeOffset At, List<CaseResult> Cases);

public sealed class EvalRunner(IReadOnlyList<IEvaluator> evaluators, int maxParallel = 4)
{
    public static readonly F1Evaluator F1 = new();

    public async Task<CaseResult> RunCaseAsync(AIAgent agent, TestCase testCase, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        AgentResponse agentResponse = await agent.RunAsync(testCase.Input, cancellationToken: ct);   // fresh session per case
        sw.Stop();

        var response = new ChatResponse([.. agentResponse.Messages]) { Usage = agentResponse.Usage };
        ChatMessage[] input = [new(ChatRole.User, testCase.Input)];
        var scores = new List<MetricScore>();

        foreach (IEvaluator evaluator in evaluators)
        {
            EvaluationResult result = await evaluator.EvaluateAsync(input, response, additionalContext: [new TestCaseContext(testCase)], cancellationToken: ct);
            foreach (EvaluationMetric m in result.Metrics.Values)
                if (m is BooleanMetric b) scores.Add(new(m.Name, b.Value == true ? 1 : 0, b.Value == true, m.Reason ?? ""));
        }

        // F1 overlap with the reference answer: a soft, numeric signal (no pass/fail on its own).
        EvaluationResult f1 = await F1.EvaluateAsync(response, additionalContext: [new F1EvaluatorContext(testCase.Reference)], cancellationToken: ct);
        scores.Add(new("F1 vs reference", f1.Get<NumericMetric>(F1Evaluator.F1MetricName).Value ?? 0, null, ""));

        return new CaseResult(testCase.Id, testCase.Category, testCase.Input, agentResponse.Text, sw.ElapsedMilliseconds, agentResponse.Usage?.TotalTokenCount ?? 0, scores);
    }

    public async Task<RunResult> RunAsync(string version, AIAgent agent, IReadOnlyList<TestCase> cases, CancellationToken ct = default)
    {
        using var gate = new SemaphoreSlim(maxParallel);   // bounded parallelism: respect provider rate limits
        CaseResult[] results = await Task.WhenAll(cases.Select(async c =>
        {
            await gate.WaitAsync(ct);
            try { return await RunCaseAsync(agent, c, ct); }
            finally { gate.Release(); }
        }));
        return new RunResult(version, DateTimeOffset.UtcNow, [.. results]);
    }
}

// ── Scoring, gates, regression ────────────────────────────────────────────────────────

public sealed record Gate(string Metric, double Minimum);

public sealed record GateOutcome(string Metric, double Value, double Minimum, bool Passed);

public static class Scorecard
{
    public static Dictionary<string, double> Aggregate(RunResult run)
    {
        var card = run.Cases.SelectMany(c => c.Metrics).GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.Average(m => m.Value));
        card["Case pass rate"] = run.Cases.Average(c => c.Passed ? 1.0 : 0.0);
        card["p95 latency ms"] = Percentile(run.Cases.Select(c => (double)c.LatencyMs), 0.95);
        card["Total tokens"] = run.Cases.Sum(c => c.Tokens);
        return card;
    }

    public static List<GateOutcome> CheckGates(Dictionary<string, double> card, IEnumerable<Gate> gates) =>
        [.. gates.Select(g => new GateOutcome(g.Metric, card.GetValueOrDefault(g.Metric), g.Minimum, card.GetValueOrDefault(g.Metric) >= g.Minimum))];

    /// <summary>Cases that passed in the baseline but fail now — the most important list in any eval report.</summary>
    public static List<(CaseResult Before, CaseResult After)> Regressions(RunResult baseline, RunResult candidate) =>
        [.. candidate.Cases
            .Join(baseline.Cases, c => c.CaseId, b => b.CaseId, (c, b) => (Before: b, After: c))
            .Where(p => p.Before.Passed && !p.After.Passed)];

    private static double Percentile(IEnumerable<double> values, double p)
    {
        double[] sorted = [.. values.Order()];
        return sorted.Length == 0 ? 0 : sorted[Math.Clamp((int)Math.Ceiling(p * sorted.Length) - 1, 0, sorted.Length - 1)];
    }
}

public static class Reports
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static void SaveRun(RunResult run, string path) => File.WriteAllText(path, JsonSerializer.Serialize(run, Json));

    public static RunResult? LoadRun(string path) => File.Exists(path) ? JsonSerializer.Deserialize<RunResult>(File.ReadAllText(path), Json) : null;

    public static string Markdown(RunResult run, Dictionary<string, double> card, List<GateOutcome> gates, RunResult? baseline)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Evaluation report — {run.Version}");
        sb.AppendLine($"_Run at {run.At:u}, {run.Cases.Count} cases{(baseline is null ? "" : $", baseline {baseline.Version}")}_\n");
        sb.AppendLine($"**Verdict: {(gates.All(g => g.Passed) ? "✅ PASS" : "❌ FAIL")}**\n");

        sb.AppendLine("| Gate | Value | Minimum | Result |\n|---|---|---|---|");
        foreach (GateOutcome g in gates) sb.AppendLine($"| {g.Metric} | {g.Value:0.00} | {g.Minimum:0.00} | {(g.Passed ? "✅" : "❌")} |");

        Dictionary<string, double>? before = baseline is null ? null : Scorecard.Aggregate(baseline);
        sb.AppendLine("\n| Metric | Value | Δ vs baseline |\n|---|---|---|");
        foreach ((string name, double value) in card)
            sb.AppendLine($"| {name} | {value:0.00} | {(before?.TryGetValue(name, out double b) == true ? $"{value - b:+0.00;-0.00;0.00}" : "—")} |");

        sb.AppendLine("\n| Case | Category | Pass | Failed checks |\n|---|---|---|---|");
        foreach (CaseResult c in run.Cases.OrderBy(c => c.CaseId))
            sb.AppendLine($"| {c.CaseId} | {c.Category} | {(c.Passed ? "✅" : "❌")} | {string.Join("; ", c.Metrics.Where(m => m.Passed == false).Select(m => $"{m.Name}: {m.Reason}"))} |");

        return sb.ToString();
    }
}
