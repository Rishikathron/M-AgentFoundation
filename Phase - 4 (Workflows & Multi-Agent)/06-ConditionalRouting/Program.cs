// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 4 · 06 — CONDITIONAL ROUTING (edges that decide where data goes)       ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    Process Framework: step.OnEvent("Approved").SendEventTo(approveStep) —     ║
// ║    the STEP chooses which event to emit, the process wires event → step.     ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    The EDGE carries the decision. Three routing tools, from simple to rich:   ║
// ║    • AddEdge<T>(from, to, condition, label)  — every matching edge fires      ║
// ║      (NOT first-match!). Labels show up in Mermaid / DOT diagrams.            ║
// ║    • AddSwitch(from, sw => sw.AddCase(..).WithDefault(..)) — first match wins ║
// ║      (seen in 01).                                                            ║
// ║    • AddFanOutEdge<T>(from, targets, selector, label) — the selector returns  ║
// ║      the INDEXES of the targets → one message can go to several targets.      ║
// ║                                                                              ║
// ║  REAL-WORLD PATTERN — "LLM decides, code routes"                              ║
// ║    The LLM only CLASSIFIES (typed output + confidence). Deterministic edges   ║
// ║    do the routing, so routes are auditable, testable and safe. Low            ║
// ║    confidence → human queue. LLM outage → rule-based fallback.                ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Labelled conditional edges (loan decision) + Mermaid / DOT  (offline)   ║
// ║    2. Multi-target routing with AddFanOutEdge selector            (offline)   ║
// ║    3. LLM classifier → switch → queues, with confidence gate + fallback       ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

Ui.Title("Phase 4 · 06 — Conditional routing");

await Ui.RunDemosAsync(
    ("Demo 1: Labelled conditional edges (offline)", ConditionalEdgesAsync),
    ("Demo 2: One message → several targets (offline)", MultiTargetAsync),
    ("Demo 3: LLM classifies, code routes", LlmRoutingAsync));

async Task ConditionalEdgesAsync()
{
    var score = new ScoreApplicationExecutor();
    var approve = new DecisionExecutor("AutoApprove", "✅ approved automatically");
    var review = new DecisionExecutor("ManualReview", "🧑‍💼 sent to an underwriter");
    var reject = new DecisionExecutor("Reject", "❌ rejected with reason letter");

    // Each AddEdge has its own condition. ALL edges whose condition is true fire —
    // so the conditions must be mutually exclusive when you want exactly one route.
    Workflow workflow = new WorkflowBuilder(score)
        .AddEdge<ScoredApplication>(score, approve, a => a!.Score >= 700, label: "score ≥ 700")
        .AddEdge<ScoredApplication>(score, review, a => a!.Score is >= 600 and < 700, label: "600–699")
        .AddEdge<ScoredApplication>(score, reject, a => a!.Score < 600, label: "score < 600")
        .WithOutputFrom(approve, review, reject)
        .WithName("LoanDecision")
        .Build();

    LoanApplication[] applications =
    [
        new("Asha", Income: 120_000, Debt: 10_000, MissedPayments: 0),
        new("Ben", Income: 60_000, Debt: 25_000, MissedPayments: 1),
        new("Chen", Income: 30_000, Debt: 28_000, MissedPayments: 4),
    ];

    foreach (LoanApplication application in applications)
    {
        await using Run run = await InProcessExecution.RunAsync(workflow, application);
        string decision = run.NewEvents.OfType<WorkflowOutputEvent>().Single().As<string>()!;
        Ui.Info($"{application.Applicant,-5} → {decision}");
    }

    Ui.Info("Labels appear on the arrows. Mermaid (paste into https://mermaid.live):");
    Console.WriteLine(WorkflowVisualizer.ToMermaidString(workflow));
    Ui.Info("Graphviz DOT (paste into https://dreampuf.github.io/GraphvizOnline):");
    Console.WriteLine(WorkflowVisualizer.ToDotString(workflow));
}

async Task MultiTargetAsync()
{
    var triage = new IncidentTriageExecutor();
    // The ORDER of this array matters: the selector returns indexes into it.
    ExecutorBinding[] teams =
    [
        new TeamExecutor("Engineering"),   // 0
        new TeamExecutor("Security"),      // 1
        new TeamExecutor("Legal"),         // 2
        new TeamExecutor("Comms"),         // 3
    ];

    Workflow workflow = new WorkflowBuilder(triage)
        .AddFanOutEdge<Incident>(triage, teams, (incident, _) => SelectTeams(incident!), label: "by impact")
        .WithOutputFrom(teams)
        .Build();

    Incident[] incidents =
    [
        new("API latency above SLO", CustomerFacing: false, DataExposed: false),
        new("Login page down for all users", CustomerFacing: true, DataExposed: false),
        new("Customer emails leaked in public bucket", CustomerFacing: true, DataExposed: true),
    ];

    foreach (Incident incident in incidents)
    {
        await using Run run = await InProcessExecution.RunAsync(workflow, incident);
        string[] notified = [.. run.NewEvents.OfType<WorkflowOutputEvent>().Select(o => o.As<string>()!)];
        Ui.Info($"\"{incident.Title}\" → {string.Join(" + ", notified)}");
    }

    // A pure function is easy to unit test — keep routing rules out of the executors.
    static IEnumerable<int> SelectTeams(Incident incident)
    {
        yield return 0;                                  // engineering always fixes it
        if (incident.DataExposed) { yield return 1; yield return 2; }
        if (incident.CustomerFacing) yield return 3;
    }
}

async Task LlmRoutingAsync()
{
    IChatClient chatClient = AIClients.CreateChatClient();
    AIAgent classifierAgent = chatClient.AsAIAgent(name: "Classifier",
        instructions: """
            Classify the customer message into exactly one category: Billing, Technical, Account or Other.
            Set confidence between 0 and 1. Be honest: vague messages get low confidence.
            """);

    var classify = new LlmClassifierExecutor(classifierAgent, minConfidence: 0.6);
    var billing = new QueueExecutor("BillingQueue");
    var technical = new QueueExecutor("TechnicalQueue");
    var account = new QueueExecutor("AccountQueue");
    var human = new QueueExecutor("HumanTriage");

    Workflow workflow = new WorkflowBuilder(classify)
        .AddSwitch(classify, sw => sw
            .AddCase<RoutedTicket>(t => t!.NeedsHuman, [human])                  // gate first
            .AddCase<RoutedTicket>(t => t!.Category == TicketCategory.Billing, [billing])
            .AddCase<RoutedTicket>(t => t!.Category == TicketCategory.Technical, [technical])
            .AddCase<RoutedTicket>(t => t!.Category == TicketCategory.Account, [account])
            .WithDefault([human]))
        .WithOutputFrom(billing, technical, account, human)
        .Build();

    string[] messages =
    [
        "I was charged twice for my March subscription.",
        "The mobile app crashes every time I open the camera.",
        "Please change the email address on my profile.",
        "hmm, something is weird",
    ];

    foreach (string message in messages)
    {
        await using Run run = await InProcessExecution.RunAsync(workflow, message);
        List<WorkflowEvent> events = [.. run.NewEvents];
        if (events.OfType<ExecutorFailedEvent>().FirstOrDefault() is { } failed)
            throw failed.Data ?? new InvalidOperationException($"{failed.ExecutorId} failed");
        Ui.User(message);
        Ui.Agent("router", events.OfType<WorkflowOutputEvent>().Single().As<string>()!);
    }
}

// ── Messages ──────────────────────────────────────────────────────────────────────────
public sealed record LoanApplication(string Applicant, int Income, int Debt, int MissedPayments);
public sealed record ScoredApplication(LoanApplication Application, int Score);
public sealed record Incident(string Title, bool CustomerFacing, bool DataExposed);

public enum TicketCategory { Billing, Technical, Account, Other }

[Description("Classification of one customer message.")]
public sealed record TicketClassification(TicketCategory Category, [property: Description("0..1")] double Confidence);

public sealed record RoutedTicket(string Text, TicketCategory Category, double Confidence, bool NeedsHuman, string DecidedBy);

// ── Executors ─────────────────────────────────────────────────────────────────────────
internal sealed class ScoreApplicationExecutor() : Executor<LoanApplication, ScoredApplication>("Score")
{
    public override ValueTask<ScoredApplication> HandleAsync(LoanApplication message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        double debtRatio = (double)message.Debt / message.Income;
        int score = (int)(800 - debtRatio * 300 - message.MissedPayments * 60);
        return ValueTask.FromResult(new ScoredApplication(message, score));
    }
}

[YieldsOutput(typeof(string))]
internal sealed class DecisionExecutor(string id, string action) : Executor<ScoredApplication>(id)
{
    public override ValueTask HandleAsync(ScoredApplication message, IWorkflowContext context, CancellationToken cancellationToken = default) =>
        context.YieldOutputAsync($"score {message.Score} → {action}", cancellationToken);
}

internal sealed class IncidentTriageExecutor() : Executor<Incident, Incident>("Triage")
{
    public override ValueTask<Incident> HandleAsync(Incident message, IWorkflowContext context, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(message);
}

[YieldsOutput(typeof(string))]
internal sealed class TeamExecutor(string team) : Executor<Incident>(team)
{
    public override ValueTask HandleAsync(Incident message, IWorkflowContext context, CancellationToken cancellationToken = default) =>
        context.YieldOutputAsync($"📟{Id}", cancellationToken);
}

/// <summary>
/// The LLM only classifies. If it is unsure (low confidence) the ticket goes to a human.
/// If the model is unavailable (quota, outage) we degrade to keyword rules instead of failing.
/// </summary>
internal sealed class LlmClassifierExecutor(AIAgent agent, double minConfidence) : Executor<string, RoutedTicket>("Classify")
{
    public override async ValueTask<RoutedTicket> HandleAsync(string message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            AgentResponse<TicketClassification> response = await agent.RunAsync<TicketClassification>(message, cancellationToken: cancellationToken);
            TicketClassification c = response.Result;
            return new RoutedTicket(message, c.Category, c.Confidence, NeedsHuman: c.Confidence < minConfidence, DecidedBy: "LLM");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            TicketCategory category = KeywordRules(message);
            return new RoutedTicket(message, category, 0.5, NeedsHuman: category == TicketCategory.Other,
                DecidedBy: $"rules (LLM unavailable: {ex.GetType().Name})");
        }
    }

    private static TicketCategory KeywordRules(string text)
    {
        string t = text.ToLowerInvariant();
        if (t.Contains("charge") || t.Contains("invoice") || t.Contains("refund")) return TicketCategory.Billing;
        if (t.Contains("crash") || t.Contains("error") || t.Contains("bug")) return TicketCategory.Technical;
        if (t.Contains("email") || t.Contains("password") || t.Contains("profile")) return TicketCategory.Account;
        return TicketCategory.Other;
    }
}

[YieldsOutput(typeof(string))]
internal sealed class QueueExecutor(string queue) : Executor<RoutedTicket>(queue)
{
    public override ValueTask HandleAsync(RoutedTicket message, IWorkflowContext context, CancellationToken cancellationToken = default) =>
        context.YieldOutputAsync(
            $"{Id}  (category={message.Category}, confidence={message.Confidence:0.00}, decided by {message.DecidedBy})",
            cancellationToken);
}
