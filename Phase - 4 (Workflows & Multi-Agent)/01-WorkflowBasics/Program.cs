// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 4 · 01 — WORKFLOW BASICS (graphs of executors)  · no LLM calls          ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    SK Process Framework: KernelProcess, steps (KernelProcessStep), events     ║
// ║    → OnEvent(...).SendEventTo(...).                                           ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF — Workflows (Microsoft.Agents.AI.Workflows)              ║
// ║    • EXECUTOR = a node. Receives a typed message, returns/sends messages.     ║
// ║        - class : Executor<TIn,TOut> / Executor<TIn>                          ║
// ║        - lambda: Func<TIn,TOut>.BindAsExecutor("id")                          ║
// ║        - agent : agent.BindAsExecutor()           (Phase 4 · 02)             ║
// ║    • EDGE = how messages flow: AddEdge, conditional edges, AddSwitch,         ║
// ║      AddFanOutEdge (parallel) and AddFanInBarrierEdge (wait for all).         ║
// ║    • Execution runs in SUPER-STEPS (like Pregel): all ready executors run,    ║
// ║      then their messages are delivered, then the next step starts.            ║
// ║    • Outputs: context.YieldOutputAsync(..) → WorkflowOutputEvent.            ║
// ║    • Everything is deterministic code — agents are optional!                 ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Sequential pipeline: lambda executor → class executor                  ║
// ║    2. Conditional routing with a switch                                       ║
// ║    3. Fan-out / fan-in (parallel analysis + aggregation)                      ║
// ║    4. Streaming events, shared state and a Mermaid diagram                    ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using MafLearning.Shared;
using Microsoft.Agents.AI.Workflows;

Ui.Title("Phase 4 · 01 — Workflow basics (no LLM)");

await Ui.RunDemosAsync(
    ("Demo 1: Sequential pipeline", SequentialAsync),
    ("Demo 2: Conditional routing (switch)", SwitchAsync),
    ("Demo 3: Fan-out / fan-in", FanOutFanInAsync),
    ("Demo 4: Streaming events, shared state, Mermaid", StreamingAsync));

async Task SequentialAsync()
{
    // Lambda executor: string → string
    Func<string, string> normalize = text => text.Trim().ToUpperInvariant();
    ExecutorBinding normalizeExec = normalize.BindAsExecutor("Normalize");

    // Class executor: string → (yields output)
    var reverse = new ReverseTextExecutor();

    Workflow workflow = new WorkflowBuilder(normalizeExec)
        .AddEdge(normalizeExec, reverse)
        .WithOutputFrom(reverse)
        .Build();

    await using Run run = await InProcessExecution.RunAsync(workflow, "   hello workflows  ");
    foreach (WorkflowEvent evt in run.NewEvents)
    {
        switch (evt)
        {
            case ExecutorInvokedEvent e: Ui.Info($"▶ {e.ExecutorId} invoked"); break;
            case WorkflowOutputEvent e: Ui.Agent("output", e.As<string>()!); break;
            case ExecutorFailedEvent e: Ui.Warn($"{e.ExecutorId} failed: {e.Data?.Message}"); break;
        }
    }
}

async Task SwitchAsync()
{
    var classify = new ClassifyTicketExecutor();
    var urgent = new HandleTicketExecutor("UrgentTeam", "📟 paging on-call engineer");
    var billing = new HandleTicketExecutor("BillingTeam", "💳 sent to billing queue");
    var general = new HandleTicketExecutor("GeneralTeam", "📨 added to general backlog");

    // A switch evaluates cases in order; the first match wins, otherwise the default.
    Workflow workflow = new WorkflowBuilder(classify)
        .AddSwitch(classify, sw => sw
            .AddCase<Ticket>(t => t!.Priority == Priority.High, [urgent])
            .AddCase<Ticket>(t => t!.Text.Contains("invoice", StringComparison.OrdinalIgnoreCase), [billing])
            .WithDefault([general]))
        .WithOutputFrom(urgent, billing, general)
        .Build();

    foreach (string text in new[] { "The site is DOWN for all users!", "My invoice is wrong", "How do I change my avatar?" })
    {
        await using Run run = await InProcessExecution.RunAsync(workflow, text);
        string output = run.NewEvents.OfType<WorkflowOutputEvent>().Single().As<string>()!;
        Ui.Info($"\"{text}\" → {output}");
    }
}

async Task FanOutFanInAsync()
{
    Func<string, string> split = text => text;   // just forwards the text to all branches
    ExecutorBinding start = split.BindAsExecutor("Start");

    // Three independent analyses run in the SAME super-step (in parallel).
    Func<string, Metric> words = t => new Metric("words", t.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
    Func<string, Metric> chars = t => new Metric("characters", t.Length);
    Func<string, Metric> vowels = t => new Metric("vowels", t.Count("aeiouAEIOU".Contains));
    ExecutorBinding[] analyzers = [words.BindAsExecutor("Words"), chars.BindAsExecutor("Chars"), vowels.BindAsExecutor("Vowels")];

    var aggregate = new AggregateMetricsExecutor(expected: analyzers.Length);

    Workflow workflow = new WorkflowBuilder(start)
        .AddFanOutEdge(start, analyzers)                 // 1 → many
        .AddFanInBarrierEdge(analyzers, aggregate)       // many → 1 (waits for all)
        .WithOutputFrom(aggregate)
        .Build();

    await using Run run = await InProcessExecution.RunAsync(workflow, "Agent Framework makes multi agent apps easy");
    // NewEvents returns the events since the last read — enumerate it ONCE and keep the list.
    List<WorkflowEvent> events = [.. run.NewEvents];
    Ui.Agent("output", events.OfType<WorkflowOutputEvent>().Single().As<string>()!);
    Ui.Info($"Super-steps used: {events.OfType<SuperStepCompletedEvent>().Count()} (start → analyzers in parallel → aggregate)");
}

async Task StreamingAsync()
{
    var counter = new CountWordsExecutor();
    var report = new ReportExecutor();

    Workflow workflow = new WorkflowBuilder(counter)
        .AddEdge(counter, report)
        .WithOutputFrom(report)
        .Build();

    // Streaming = events arrive while the workflow runs (great for UIs / progress bars).
    await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, "one two three four five");
    await foreach (WorkflowEvent evt in run.WatchStreamAsync())
    {
        switch (evt)
        {
            case ProgressEvent p: Ui.Info($"   [custom event] {p.Data}"); break;
            case SuperStepCompletedEvent s: Ui.Info($"── super-step {s.StepNumber} done"); break;
            case WorkflowOutputEvent o: Ui.Agent("output", o.As<string>()!); break;
        }
    }

    Ui.Info("Mermaid diagram (paste into https://mermaid.live or a ```mermaid block):");
    Console.WriteLine(WorkflowVisualizer.ToMermaidString(workflow));
}

// ── Messages ──────────────────────────────────────────────────────────────────────────
public enum Priority { Low, High }
public sealed record Ticket(string Text, Priority Priority);
public sealed record Metric(string Name, int Value);

// ── Executors ─────────────────────────────────────────────────────────────────────────
[YieldsOutput(typeof(string))]   // executors must declare what they yield
internal sealed class ReverseTextExecutor() : Executor<string>("Reverse")
{
    public override async ValueTask HandleAsync(string message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        string reversed = new(message.Reverse().ToArray());
        await context.YieldOutputAsync(reversed, cancellationToken);
    }
}

internal sealed class ClassifyTicketExecutor() : Executor<string, Ticket>("Classify")
{
    // The return value is sent along the outgoing edges (here: into the switch).
    public override ValueTask<Ticket> HandleAsync(string message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        bool urgent = message.Contains("down", StringComparison.OrdinalIgnoreCase) || message.Contains('!');
        return ValueTask.FromResult(new Ticket(message, urgent ? Priority.High : Priority.Low));
    }
}

[YieldsOutput(typeof(string))]   // executors must declare what they yield
internal sealed class HandleTicketExecutor(string id, string action) : Executor<Ticket>(id)
{
    public override ValueTask HandleAsync(Ticket message, IWorkflowContext context, CancellationToken cancellationToken = default) =>
        context.YieldOutputAsync($"{Id}: {action}", cancellationToken);
}

[YieldsOutput(typeof(string))]   // executors must declare what they yield
internal sealed class AggregateMetricsExecutor(int expected) : Executor<Metric>("Aggregate")
{
    // The fan-in barrier delivers every branch result; we collect until we have them all.
    private readonly List<Metric> _received = [];

    public override async ValueTask HandleAsync(Metric message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        _received.Add(message);
        if (_received.Count < expected) return;

        await context.YieldOutputAsync(string.Join(", ", _received.OrderBy(m => m.Name).Select(m => $"{m.Name}={m.Value}")), cancellationToken);
        _received.Clear();
    }
}

/// <summary>A custom event type — executors can publish anything to observers.</summary>
internal sealed class ProgressEvent(string message) : WorkflowEvent(message);

internal sealed class CountWordsExecutor() : Executor<string, int>("CountWords")
{
    public override async ValueTask<int> HandleAsync(string message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        int count = message.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        // State is private to an executor by default; a named scope shares it with other executors.
        // Updates are applied at the end of the super-step (and are saved in checkpoints).
        await context.QueueStateUpdateAsync("originalText", message, scopeName: "shared", cancellationToken);
        await context.AddEventAsync(new ProgressEvent($"counted {count} words"), cancellationToken);
        return count;
    }
}

[YieldsOutput(typeof(string))]   // executors must declare what they yield
internal sealed class ReportExecutor() : Executor<int>("Report")
{
    public override async ValueTask HandleAsync(int message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        string? original = await context.ReadStateAsync<string>("originalText", scopeName: "shared", cancellationToken);
        await context.AddEventAsync(new ProgressEvent("building report"), cancellationToken);
        await context.YieldOutputAsync($"\"{original}\" has {message} words", cancellationToken);
    }
}
