// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 6 · 03 — EVALUATION: RESPONSE QUALITY (LLM-as-judge + reports)          ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    SK had no built-in evaluation story — you hand-rolled "ask another model   ║
// ║    to grade the answer" prompts or used Azure AI Foundry / promptflow.        ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF — Microsoft.Extensions.AI.Evaluation (works with ANY    ║
// ║  IChatClient / agent):                                                        ║
// ║    IEvaluator                     → grades (messages, response) → metrics     ║
// ║    RelevanceEvaluator, CoherenceEvaluator, FluencyEvaluator,                  ║
// ║    GroundednessEvaluator(+ GroundednessEvaluatorContext), CompletenessEval…   ║
// ║    ChatConfiguration              → which model is the JUDGE                  ║
// ║    NumericMetric 1-5 + Interpretation (Rating, Failed)                        ║
// ║    DiskBasedReportingConfiguration → stores results + caches judge calls      ║
// ║    HtmlReportWriter               → a shareable HTML dashboard                ║
// ║    (CLI: dotnet tool install Microsoft.Extensions.AI.Evaluation.Console)      ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Evaluate one answer for Relevance (quick, in-memory)                   ║
// ║    2. Groundedness: is the answer supported by the retrieved context?         ║
// ║    3. Reporting: scenario runs stored on disk + HTML report                   ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;
using Microsoft.Extensions.AI.Evaluation.Quality;
using Microsoft.Extensions.AI.Evaluation.Reporting;
using Microsoft.Extensions.AI.Evaluation.Reporting.Formats.Html;
using Microsoft.Extensions.AI.Evaluation.Reporting.Storage;

Ui.Title("Phase 6 · 03 — Evaluation: response quality");

// The JUDGE model. In real projects use a stronger model than the one under test (e.g. gpt-4o).
// Our free model is a *reasoning* model: some evaluators cap MaxOutputTokens, and the model then
// spends the whole budget "thinking" and returns an empty answer. ConfigureOptions removes the cap.
IChatClient judgeClient = AIClients.CreateChatClient()
    .AsBuilder()
    .ConfigureOptions(o => o.MaxOutputTokens = null)
    .Build();
var judge = new ChatConfiguration(judgeClient);

// The system under test: a small agent answering from a policy document.
const string Policy = "Contoso return policy: items can be returned within 30 days with a receipt. " +
                      "Electronics have a 15-day window. Refunds go to the original payment method within 5 business days.";
AIAgent agent = AIClients.CreateChatClient().AsAIAgent(
    name: "SupportBot",
    instructions: $"Answer ONLY from this policy, in one or two sentences:\n{Policy}");

const string Question = "How long do I have to return a laptop, and how do I get my money back?";
AgentResponse? answer = null;

await Ui.RunDemosAsync(
    ("Demo 1: Relevance (LLM-as-judge)", RelevanceAsync),
    ("Demo 2: Groundedness against the policy", GroundednessAsync),
    ("Demo 3: Disk-based reporting + HTML report", ReportingAsync));

async Task<AgentResponse> GetAnswerAsync()
{
    if (answer is null)
    {
        Ui.User(Question);
        answer = await agent.RunAsync(Question);
        Ui.Agent(agent.Name!, answer.Text);
    }
    return answer;
}

async Task RelevanceAsync()
{
    AgentResponse response = await GetAnswerAsync();

    IEvaluator evaluator = new RelevanceEvaluator();
    EvaluationResult result = await evaluator.EvaluateAsync(
        [new ChatMessage(ChatRole.User, Question)],
        new ChatResponse(response.Messages.ToList()),
        judge);

    PrintMetrics(result);
}

async Task GroundednessAsync()
{
    AgentResponse response = await GetAnswerAsync();

    // Some evaluators need extra context — Groundedness needs the source material.
    EvaluationResult result = await new GroundednessEvaluator().EvaluateAsync(
        [new ChatMessage(ChatRole.User, Question)],
        new ChatResponse(response.Messages.ToList()),
        judge,
        additionalContext: [new GroundednessEvaluatorContext(Policy)]);

    PrintMetrics(result);
}

async Task ReportingAsync()
{
    AgentResponse response = await GetAnswerAsync();
    string storage = Path.Combine(AppContext.BaseDirectory, "eval-results");

    // Stores every result on disk AND caches the judge's responses (re-runs are free + deterministic).
    ReportingConfiguration reporting = DiskBasedReportingConfiguration.Create(
        storageRootPath: storage,
        evaluators: [new RelevanceEvaluator(), new GroundednessEvaluator()],
        chatConfiguration: judge,
        enableResponseCaching: true,
        executionName: "learning-run");

    await using (ScenarioRun run = await reporting.CreateScenarioRunAsync("SupportBot.ReturnPolicy"))
    {
        EvaluationResult result = await run.EvaluateAsync(
            [new ChatMessage(ChatRole.User, Question)],
            new ChatResponse(response.Messages.ToList()),
            additionalContext: [new GroundednessEvaluatorContext(Policy)]);
        PrintMetrics(result);
    }   // disposing the ScenarioRun writes the result to the store

    // Turn everything stored for this execution into an HTML dashboard.
    var results = new List<ScenarioRunResult>();
    await foreach (ScenarioRunResult r in reporting.ResultStore.ReadResultsAsync(executionName: "learning-run"))
        results.Add(r);

    string reportPath = Path.Combine(storage, "report.html");
    await new HtmlReportWriter(reportPath).WriteReportAsync(results);
    Ui.Info($"{results.Count} scenario result(s) → HTML report: {reportPath}");
}

static void PrintMetrics(EvaluationResult result)
{
    foreach (EvaluationMetric metric in result.Metrics.Values)
    {
        string value = metric switch
        {
            NumericMetric n => n.Value?.ToString("0.#") ?? "n/a",
            BooleanMetric b => b.Value?.ToString() ?? "n/a",
            StringMetric s => s.Value ?? "n/a",
            _ => "?",
        };
        EvaluationMetricInterpretation? i = metric.Interpretation;
        string verdict = i is null ? "" : $"{i.Rating}{(i.Failed ? " ❌ FAILED" : " ✅")}";
        Ui.Info($"{metric.Name,-14} = {value,-4} {verdict}");
        if (!string.IsNullOrWhiteSpace(metric.Reason)) Ui.Info($"   reason: {metric.Reason}");
        foreach (var d in metric.Diagnostics ?? []) Ui.Warn($"   {d.Severity}: {d.Message}");
    }
}
