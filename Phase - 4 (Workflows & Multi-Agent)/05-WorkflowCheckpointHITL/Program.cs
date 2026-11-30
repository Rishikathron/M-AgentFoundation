// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 4 · 05 — WORKFLOW CHECKPOINTS + HUMAN IN THE LOOP  · no LLM calls        ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    SK Process: external events (ProcessStepEvents / EmitExternalEvent) and   ║
// ║    process state persisted by a process runtime (Dapr / Orleans).            ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    • RequestPort<TRequest,TResponse> = a node that asks the OUTSIDE world.    ║
// ║      The workflow emits a RequestInfoEvent and pauses until you call          ║
// ║      run.SendResponseAsync(request.CreateResponse(answer)).                  ║
// ║    • CheckpointManager saves the whole workflow state after every super-step  ║
// ║      (executor state, shared state, pending messages and requests).          ║
// ║        CheckpointManager.CreateInMemory()  or                                ║
// ║        CheckpointManager.CreateJson(new FileSystemJsonCheckpointStore(dir))   ║
// ║    • ResumeStreamingAsync(workflow, checkpoint, manager) continues later —    ║
// ║      even in a new process, days later (manager approval, long jobs, ...).    ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Expense approval: workflow pauses, the "manager" answers, it finishes   ║
// ║    2. Durable pause: stop while waiting → "restart" → resume from disk        ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using MafLearning.Shared;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Agents.AI.Workflows.Checkpointing;

Ui.Title("Phase 4 · 05 — Checkpoints & human in the loop (no LLM)");

await Ui.RunDemosAsync(
    ("Demo 1: Request/response with a human", ApprovalAsync),
    ("Demo 2: Pause, restart, resume from a checkpoint on disk", DurableResumeAsync));

async Task ApprovalAsync()
{
    Workflow workflow = ExpenseWorkflow.Build();
    CheckpointManager checkpoints = CheckpointManager.CreateInMemory();

    await using StreamingRun run = await InProcessExecution.RunStreamingAsync(
        workflow, new ExpenseClaim("Asha", 420m, "Conference ticket"), checkpoints);

    await foreach (WorkflowEvent evt in run.WatchStreamAsync())
    {
        switch (evt)
        {
            case RequestInfoEvent request:
                await AnswerAsManagerAsync(run, request);
                break;
            case SuperStepCompletedEvent step:
                Ui.Info($"── super-step {step.StepNumber} done · checkpoint {Short(step.CompletionInfo?.Checkpoint)}");
                break;
            case WorkflowOutputEvent output:
                Ui.Agent("result", output.As<string>()!);
                break;
        }
    }
    Ui.Info($"Checkpoints taken: {run.Checkpoints.Count}");
}

async Task DurableResumeAsync()
{
    var directory = new DirectoryInfo(Path.Combine(AppContext.BaseDirectory, "checkpoints"));
    if (directory.Exists) directory.Delete(recursive: true);
    directory.Create();

    CheckpointInfo? savedCheckpoint;

    // ── "Process 1": submit the claim, then shut down while the manager is away. ──────────
    using (var store = new FileSystemJsonCheckpointStore(directory))
    {
        CheckpointManager manager = CheckpointManager.CreateJson(store);
        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(
            ExpenseWorkflow.Build(), new ExpenseClaim("Vikram", 2_600m, "New laptop"), manager);

        await foreach (WorkflowEvent evt in run.WatchStreamAsync())
        {
            if (evt is RequestInfoEvent) { Ui.Warn("Manager is on holiday — app shuts down while waiting."); break; }
        }
        savedCheckpoint = run.LastCheckpoint;
    }
    Ui.Info($"Saved checkpoint {Short(savedCheckpoint)} · files on disk: {directory.GetFiles("*", SearchOption.AllDirectories).Length}");

    // ── "Process 2": new store, new workflow instance, same checkpoint folder. ────────────
    Ui.Info("…two days later, the app starts again and resumes from disk…");
    using (var store = new FileSystemJsonCheckpointStore(directory))
    {
        CheckpointManager manager = CheckpointManager.CreateJson(store);
        await using StreamingRun run = await InProcessExecution.ResumeStreamingAsync(
            ExpenseWorkflow.Build(), savedCheckpoint!, manager);

        await foreach (WorkflowEvent evt in run.WatchStreamAsync())
        {
            if (evt is RequestInfoEvent request) await AnswerAsManagerAsync(run, request);   // pending request is re-emitted
            if (evt is WorkflowOutputEvent output) Ui.Agent("result", output.As<string>()!);
        }
    }
}

// The "human": in a real system this is a UI, an email link, a Teams card...
static async Task AnswerAsManagerAsync(StreamingRun run, RequestInfoEvent request)
{
    if (!request.Request.TryGetDataAs(out ExpenseClaim? claim)) throw new InvalidOperationException("Unexpected request type");

    bool approve = claim!.Amount <= 1_000m;
    var decision = new ApprovalDecision(approve, approve ? "Within budget" : "Too expensive — use the standard laptop");
    Ui.Warn($"⏸  Workflow waiting for manager: {claim.Employee} wants {claim.Amount:C0} for \"{claim.Purpose}\"");
    Ui.Info($"👔 Manager says: {(approve ? "APPROVE" : "REJECT")} ({decision.Comment})");

    await run.SendResponseAsync(request.Request.CreateResponse(decision));
}

static string Short(CheckpointInfo? info) => info?.CheckpointId is { } id ? id[..Math.Min(8, id.Length)] : "-";

// ── Messages (must be JSON-serializable: they are stored in checkpoints) ──────────────
public sealed record ExpenseClaim(string Employee, decimal Amount, string Purpose);
public sealed record ApprovalDecision(bool Approved, string Comment);

public static class ExpenseWorkflow
{
    //   Submit ──ExpenseClaim──▶ ManagerApproval (RequestPort) ──ApprovalDecision──▶ Finalize
    public static Workflow Build()
    {
        var submit = new SubmitExecutor();
        RequestPort approval = RequestPort.Create<ExpenseClaim, ApprovalDecision>("ManagerApproval");
        var finalize = new FinalizeExecutor();

        return new WorkflowBuilder(submit)
            .AddEdge(submit, approval)
            .AddEdge(approval, finalize)
            .WithOutputFrom(finalize)
            .Build();
    }
}

internal sealed class SubmitExecutor() : Executor<ExpenseClaim, ExpenseClaim>("Submit")
{
    public override async ValueTask<ExpenseClaim> HandleAsync(ExpenseClaim claim, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        Ui.Info($"📝 Submit: {claim.Employee} · {claim.Amount:C0} · {claim.Purpose}");
        // Remember the claim for the Finalize step — shared state survives checkpoints/restarts.
        await context.QueueStateUpdateAsync("claim", claim, scopeName: "expense", cancellationToken);
        return claim;   // flows to the RequestPort → becomes a RequestInfoEvent
    }
}

[YieldsOutput(typeof(string))]
internal sealed class FinalizeExecutor() : Executor<ApprovalDecision>("Finalize")
{
    public override async ValueTask HandleAsync(ApprovalDecision decision, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        ExpenseClaim? claim = await context.ReadStateAsync<ExpenseClaim>("claim", scopeName: "expense", cancellationToken);
        string verdict = decision.Approved ? "✅ APPROVED — reimbursement scheduled" : "❌ REJECTED";
        await context.YieldOutputAsync($"{verdict}: {claim?.Employee} {claim?.Amount:C0} ({decision.Comment})", cancellationToken);
    }
}
