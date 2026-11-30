// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 4 · 08 — SHARED STATE & STATE ISOLATION                                ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    KernelProcessStep<TState>: each step has its own State object, saved with  ║
// ║    the process. Sharing data between steps = sending it in events.            ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    State is a key/value store owned by the RUN, split into SCOPES:            ║
// ║    • default scope  → private to the executor that wrote it                   ║
// ║    • named scope    → shared by every executor using that scopeName           ║
// ║    • Writes are QUEUED (QueueStateUpdateAsync) and applied at the END of the  ║
// ║      super-step → executors running in parallel never see half-written data. ║
// ║    • ReadOrInitStateAsync, ReadStateKeysAsync, QueueClearScopeAsync.          ║
// ║    • StatefulExecutor<TState,TIn> = executor with one typed state object.     ║
// ║                                                                              ║
// ║  WHY IT MATTERS IN PRODUCTION                                                 ║
// ║    You build a Workflow ONCE (singleton) and run it for many users. Executor  ║
// ║    INSTANCE FIELDS are shared by every run → data leaks between users.        ║
// ║    Run state (or a factory binding = new executor per run) is isolated.       ║
// ║                                                                              ║
// ║  DEMOS (all offline)                                                          ║
// ║    1. Private vs shared scope, and "visible after the super-step"             ║
// ║    2. StatefulExecutor: a shopping cart accumulates typed state               ║
// ║    3. Run isolation: field leak vs run state vs factory binding               ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using MafLearning.Shared;
using Microsoft.Agents.AI.Workflows;

Ui.Title("Phase 4 · 08 — Shared state & isolation");

await Ui.RunDemosAsync(
    ("Demo 1: Scopes and super-step visibility", ScopesAsync),
    ("Demo 2: StatefulExecutor (typed state)", StatefulExecutorAsync),
    ("Demo 3: Isolation between runs", IsolationAsync));

async Task ScopesAsync()
{
    Func<string, string> start = s => s;
    ExecutorBinding startExec = start.BindAsExecutor("Start");
    var writer = new StateWriterExecutor();
    var sameStepReader = new StateReaderExecutor("SameStepReader");
    var nextStepReader = new StateReaderExecutor("NextStepReader");

    // Start ─┬─> Writer ──> NextStepReader      (step 3)
    //        └─> SameStepReader                 (step 2, parallel with Writer)
    Workflow workflow = new WorkflowBuilder(startExec)
        .AddFanOutEdge(startExec, [writer, sameStepReader])
        .AddEdge(writer, nextStepReader)
        .Build();

    await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, "order-42");
    await foreach (WorkflowEvent evt in run.WatchStreamAsync())
    {
        switch (evt)
        {
            case StateEvent s: Ui.Info($"   {s.Data}"); break;
            case SuperStepCompletedEvent s: Ui.Info($"── super-step {s.StepNumber} done (queued writes applied now)"); break;
            case ExecutorFailedEvent f: throw f.Data ?? new InvalidOperationException($"{f.ExecutorId} failed");
        }
    }
}

async Task StatefulExecutorAsync()
{
    var splitter = new CartSplitterExecutor();
    var cart = new CartExecutor();

    Workflow workflow = new WorkflowBuilder(splitter)
        .AddEdge(splitter, cart)
        .WithOutputFrom(cart)
        .Build();

    string[] order = ["coffee:4.50", "croissant:3.20", "coffee:4.50", "juice:5.00"];
    Ui.User(string.Join(", ", order));
    await using Run run = await InProcessExecution.RunAsync(workflow, order);
    List<WorkflowEvent> events = [.. run.NewEvents];
    if (events.OfType<ExecutorFailedEvent>().FirstOrDefault() is { } failed) throw failed.Data ?? new InvalidOperationException("cart failed");
    Ui.Agent("checkout", events.OfType<WorkflowOutputEvent>().Single().As<string>()!);
}

async Task IsolationAsync()
{
    // Same workflow object, three runs — exactly what a web API does per request.
    await RunThreeTimesAsync("Instance field (shared instance)", new FieldCounterExecutor("Counter"));
    await RunThreeTimesAsync("Run state (context.QueueStateUpdateAsync)", new StateCounterExecutor("Counter"));
    // Factory binding: the workflow asks the factory for a NEW executor for every run.
    await RunThreeTimesAsync("Factory binding (new executor per run)",
        ExecutorBindingExtensions.BindExecutor((id, _) => ValueTask.FromResult(new FieldCounterExecutor(id)), "Counter"));

    Ui.Warn("Only the shared instance field leaked between runs. In a multi-user app that is a data leak between tenants.");

    static async Task RunThreeTimesAsync(string label, ExecutorBinding counter)
    {
        Workflow workflow = new WorkflowBuilder(counter).WithOutputFrom(counter).Build();
        var results = new List<int>();
        for (int i = 0; i < 3; i++)
        {
            await using Run run = await InProcessExecution.RunAsync(workflow, $"request {i + 1}");
            results.Add(run.NewEvents.OfType<WorkflowOutputEvent>().Single().As<int>());
        }
        Ui.Info($"{label,-45} → counts per run: {string.Join(", ", results)}");
    }
}

// ── Messages / events ─────────────────────────────────────────────────────────────────
public sealed record CartLine(string Item, decimal Price, int TotalLines);
public sealed record CartState
{
    public Dictionary<string, int> Quantities { get; init; } = [];
    public decimal Total { get; init; }
    public int LinesSeen { get; init; }
}

internal sealed class StateEvent(string text) : WorkflowEvent(text);

// ── Demo 1 executors ──────────────────────────────────────────────────────────────────
internal sealed class StateWriterExecutor() : Executor<string, string>("Writer")
{
    public override async ValueTask<string> HandleAsync(string orderId, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        await context.QueueStateUpdateAsync("orderId", orderId, scopeName: "shared", cancellationToken);   // everyone can read
        await context.QueueStateUpdateAsync("draftNote", "internal", cancellationToken: cancellationToken); // only Writer can read
        await context.AddEventAsync(new StateEvent("Writer queued shared:orderId and private:draftNote"), cancellationToken);
        return orderId;
    }
}

internal sealed class StateReaderExecutor(string id) : Executor<string>(id)
{
    public override async ValueTask HandleAsync(string message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        string? shared = await context.ReadStateAsync<string>("orderId", scopeName: "shared", cancellationToken);
        string? privateNote = await context.ReadStateAsync<string>("draftNote", cancellationToken: cancellationToken);
        HashSet<string> keys = await context.ReadStateKeysAsync(scopeName: "shared", cancellationToken);
        await context.AddEventAsync(new StateEvent(
            $"{Id}: shared:orderId={shared ?? "<not visible yet>"}, Writer's private:draftNote={privateNote ?? "<not visible>"}, shared keys=[{string.Join(",", keys)}]"),
            cancellationToken);
    }
}

// ── Demo 2 executors ──────────────────────────────────────────────────────────────────
[SendsMessage(typeof(CartLine))]
internal sealed class CartSplitterExecutor() : Executor<string[]>("Splitter")
{
    public override async ValueTask HandleAsync(string[] lines, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        foreach (string line in lines)
        {
            string[] parts = line.Split(':');
            await context.SendMessageAsync(new CartLine(parts[0], decimal.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), lines.Length), cancellationToken: cancellationToken);
        }
    }
}

/// <summary>
/// StatefulExecutor keeps ONE typed state object in the run's state store.
/// InvokeWithStateAsync = read state → your code returns the new state → queued write.
/// </summary>
internal sealed class CartExecutor() : StatefulExecutor<CartState, CartLine>(
    id: "Cart",
    initialStateFactory: () => new CartState(),
    options: new StatefulExecutorOptions { StateKey = "cart" },
    sentMessageTypes: [],
    outputTypes: [typeof(string)],
    declareCrossRunShareable: false)
{
    public override ValueTask HandleAsync(CartLine line, IWorkflowContext context, CancellationToken cancellationToken = default) =>
        InvokeWithStateAsync(async (state, ctx, ct) =>
        {
            var quantities = new Dictionary<string, int>(state.Quantities);
            quantities[line.Item] = quantities.GetValueOrDefault(line.Item) + 1;
            CartState updated = state with { Quantities = quantities, Total = state.Total + line.Price, LinesSeen = state.LinesSeen + 1 };

            if (updated.LinesSeen == line.TotalLines)
            {
                string items = string.Join(", ", updated.Quantities.Select(q => $"{q.Value}× {q.Key}"));
                await ctx.YieldOutputAsync($"{items}  → total {updated.Total:0.00}", ct);
            }
            return updated;
        }, context, cancellationToken: cancellationToken);
}

// ── Demo 3 executors ──────────────────────────────────────────────────────────────────
[YieldsOutput(typeof(int))]
internal sealed class FieldCounterExecutor(string id) : Executor<string>(id)
{
    private int _count;   // ⚠ lives as long as the executor INSTANCE, not the run

    public override ValueTask HandleAsync(string message, IWorkflowContext context, CancellationToken cancellationToken = default) =>
        context.YieldOutputAsync(++_count, cancellationToken);
}

[YieldsOutput(typeof(int))]
internal sealed class StateCounterExecutor(string id) : Executor<string>(id)
{
    public override async ValueTask HandleAsync(string message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        int count = await context.ReadOrInitStateAsync("count", () => 0, cancellationToken: cancellationToken) + 1;
        await context.QueueStateUpdateAsync("count", count, cancellationToken: cancellationToken);
        await context.YieldOutputAsync(count, cancellationToken);
    }
}
