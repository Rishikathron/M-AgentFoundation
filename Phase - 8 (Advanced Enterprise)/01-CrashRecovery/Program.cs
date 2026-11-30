// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 8 · 01 — CRASH RECOVERY: checkpoints + idempotency + supervisors      ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHY                                                                         ║
// ║    Phase 4 · 05 showed that a workflow CAN be checkpointed. In production    ║
// ║    you also need the answers to:                                             ║
// ║      • a step threw — how do I continue without redoing finished steps?     ║
// ║      • the process DIED (OOM, deploy, node lost) — who restarts it?         ║
// ║      • a step charged a card and then crashed — will it charge twice?       ║
// ║      • a step fails every time — when do I give up and alert a human?       ║
// ║                                                                              ║
// ║  KEY APIS                                                                    ║
// ║    CheckpointManager.CreateJson(new FileSystemJsonCheckpointStore(dir))     ║
// ║    InProcessExecution.RunStreamingAsync(workflow, input, manager, sessionId) ║
// ║    manager.GetLatestCheckpointAsync(sessionId)   ← "where was I?"           ║
// ║    InProcessExecution.ResumeStreamingAsync(workflow, checkpoint, manager)    ║
// ║                                                                              ║
// ║  DEMOS (easy → production)                                                   ║
// ║    1. Step failure → resume from the latest checkpoint (finished steps skip) ║
// ║    2. Why resume re-runs a step → idempotency keys stop double charges       ║
// ║    3. REAL crash: child process dies (FailFast), supervisor restarts it     ║
// ║    4. Poison step: retry budget + backoff → dead-letter → operator resumes   ║
// ║                                                                              ║
// ║  Runs fully offline — no LLM needed (the same rules apply to agent steps).  ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.Diagnostics;
using MafLearning.Shared;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Agents.AI.Workflows.Checkpointing;

// The same exe is also the "worker" process that the supervisor in Demo 3 launches.
if (args is ["--worker", var workDir, var crashAt])
{
    return await Worker.RunAsync(workDir, crashAt);
}

Ui.Title("Phase 8 · 01 — Crash recovery");

await Ui.RunDemosAsync(
    ("Demo 1: A step fails -> resume from the latest checkpoint", ResumeAfterFailureAsync),
    ("Demo 2: Idempotency keys -> no double charge on replay", IdempotencyAsync),
    ("Demo 3: Real process crash + supervisor restart", ProcessCrashAsync),
    ("Demo 4: Poison step -> retry budget -> dead letter -> operator fix", PoisonStepAsync));
return 0;

// ── Demo 1 ────────────────────────────────────────────────────────────────────────────
// The carrier API is down on the first attempt. Instead of starting over, we ask the
// checkpoint manager "what is the last good state of this order?" and continue from there.
async Task ResumeAfterFailureAsync()
{
    using var work = new WorkDir("demo1");
    var ledger = new Ledger(work.File("ledger.txt"));
    int shipAttempts = 0;
    var pipeline = new OrderPipeline(ledger, step =>
    {
        if (step == "Ship" && ++shipAttempts == 1) throw new HttpRequestException("Carrier API 503");
    });
    const string orderSession = "order-1001";

    using var store = new FileSystemJsonCheckpointStore(work.Directory("checkpoints"));
    CheckpointManager manager = CheckpointManager.CreateJson(store);

    Ui.Info("Attempt 1: start the order workflow");
    await using (StreamingRun run = await InProcessExecution.RunStreamingAsync(
        pipeline.Build(), OrderPipeline.SampleOrder, manager, orderSession))
    {
        RunResult result = await RunResult.WatchAsync(run);
        Ui.Warn($"Attempt 1 ended: {result}");
    }

    CheckpointInfo? latest = await manager.GetLatestCheckpointAsync(orderSession);
    Ui.Info($"Latest checkpoint for '{orderSession}': {Short(latest)}  (saved after the last COMPLETED super-step)");

    Ui.Info("Attempt 2: resume — Validate, Reserve and Charge must NOT run again");
    await using (StreamingRun run = await InProcessExecution.ResumeStreamingAsync(pipeline.Build(), latest!, manager))
    {
        RunResult result = await RunResult.WatchAsync(run);
        Ui.Agent("workflow", result.ToString());
    }

    Ui.Info("Executions per step: " + pipeline.ExecutionSummary());
    Ui.Info("Ledger: " + string.Join("  ·  ", ledger.Entries));
}

// ── Demo 2 ────────────────────────────────────────────────────────────────────────────
// A checkpoint is written AFTER a super-step completes. If the process crashes INSIDE a
// step (after the side effect, before the checkpoint), resume runs that step again.
// That is "at-least-once" execution — so every side effect must be idempotent.
async Task IdempotencyAsync()
{
    foreach (bool idempotent in new[] { false, true })
    {
        using var work = new WorkDir(idempotent ? "demo2-safe" : "demo2-naive");
        var ledger = new Ledger(work.File("ledger.txt"));
        bool crashed = false;
        var pipeline = new OrderPipeline(ledger, afterEffect: step =>
        {
            // Simulate dying right after the payment provider accepted the charge.
            if (step == "Charge" && !crashed) { crashed = true; throw new IOException("process killed"); }
        }, idempotent: idempotent);

        using var store = new FileSystemJsonCheckpointStore(work.Directory("checkpoints"));
        CheckpointManager manager = CheckpointManager.CreateJson(store);

        await using (StreamingRun run = await InProcessExecution.RunStreamingAsync(
            pipeline.Build(), OrderPipeline.SampleOrder, manager, "order-1001"))
        {
            await RunResult.WatchAsync(run);
        }
        CheckpointInfo? latest = await manager.GetLatestCheckpointAsync("order-1001");
        await using (StreamingRun run = await InProcessExecution.ResumeStreamingAsync(pipeline.Build(), latest!, manager))
        {
            await RunResult.WatchAsync(run);
        }

        int charges = ledger.Entries.Count(e => e.Contains("CHARGE"));
        string label = idempotent ? "WITH idempotency key" : "naive (no key)       ";
        string line = $"{label} -> charges in ledger: {charges}";
        if (charges == 1) Ui.Agent("ledger", line + "  ✔ customer charged once");
        else Ui.Warn(line + "  ✘ customer charged twice!");
    }
    Ui.Info("Real systems pass the key to the provider too (e.g. Stripe 'Idempotency-Key' header),");
    Ui.Info("so even a retry that reaches the provider twice is de-duplicated on THEIR side.");
}

// ── Demo 3 ────────────────────────────────────────────────────────────────────────────
// No try/catch can save you from a killed process. A SUPERVISOR (here: this parent
// process; in production: Kubernetes, a Windows service, Azure Container Apps, a queue
// redelivery) starts the worker again, and the worker resumes from the checkpoint on disk.
async Task ProcessCrashAsync()
{
    using var work = new WorkDir("demo3");
    const int maxRestarts = 3;

    for (int attempt = 1; attempt <= maxRestarts; attempt++)
    {
        // Only the first worker is told to crash (right after charging the card).
        string crashAt = attempt == 1 ? "Charge" : "none";
        Ui.Info($"Supervisor: starting worker process (attempt {attempt})");
        int exitCode = await StartWorkerAsync(work.Root, crashAt);

        if (exitCode == 0)
        {
            Ui.Agent("supervisor", $"Worker finished successfully on attempt {attempt}.");
            break;
        }
        Ui.Warn($"Supervisor: worker died with exit code 0x{exitCode:X8} — restarting…");
    }

    var ledger = new Ledger(Path.Combine(work.Root, "ledger.txt"));
    Ui.Info("Ledger after the crash + restart: " + string.Join("  ·  ", ledger.Entries));
}

// ── Demo 4 ────────────────────────────────────────────────────────────────────────────
// Some failures are not transient: retrying forever burns money and hides the problem.
// Retry a few times with backoff, then park the run in a dead-letter queue with the
// checkpoint id. An operator fixes the cause and resumes — nothing is redone.
async Task PoisonStepAsync()
{
    using var work = new WorkDir("demo4");
    var ledger = new Ledger(work.File("ledger.txt"));
    bool carrierSupportsPoBoxes = false;   // the "bug" an operator has to fix
    var pipeline = new OrderPipeline(ledger, step =>
    {
        if (step == "Ship" && !carrierSupportsPoBoxes)
            throw new InvalidOperationException("Carrier rejects PO Box addresses");
    });
    const string orderSession = "order-2002";
    var deadLetters = new List<DeadLetter>();

    using var store = new FileSystemJsonCheckpointStore(work.Directory("checkpoints"));
    CheckpointManager manager = CheckpointManager.CreateJson(store);

    const int maxAttempts = 3;
    for (int attempt = 1; attempt <= maxAttempts; attempt++)
    {
        CheckpointInfo? latest = await manager.GetLatestCheckpointAsync(orderSession);
        await using StreamingRun run = latest is null
            ? await InProcessExecution.RunStreamingAsync(pipeline.Build(), OrderPipeline.PoBoxOrder, manager, orderSession)
            : await InProcessExecution.ResumeStreamingAsync(pipeline.Build(), latest, manager);

        RunResult result = await RunResult.WatchAsync(run);
        if (result.Succeeded) { Ui.Agent("workflow", result.ToString()); return; }

        TimeSpan backoff = TimeSpan.FromMilliseconds(100 * Math.Pow(2, attempt - 1));
        Ui.Warn($"Attempt {attempt}/{maxAttempts} failed: {result.Error!.Message}" +
                (attempt < maxAttempts ? $" — retry in {backoff.TotalMilliseconds:N0} ms" : ""));
        if (attempt < maxAttempts) await Task.Delay(backoff);
        else deadLetters.Add(new DeadLetter(orderSession, (await manager.GetLatestCheckpointAsync(orderSession))!, result.Error.Message));
    }

    DeadLetter parked = deadLetters.Single();
    Ui.Warn($"📮 Dead-lettered {parked.SessionId} at checkpoint {Short(parked.Checkpoint)}: {parked.Reason}");
    Ui.Info("🛠  Operator enables the PO Box service with the carrier, then replays the dead letter…");
    carrierSupportsPoBoxes = true;

    await using (StreamingRun run = await InProcessExecution.ResumeStreamingAsync(pipeline.Build(), parked.Checkpoint, manager))
    {
        RunResult result = await RunResult.WatchAsync(run);
        Ui.Agent("workflow", result.ToString());
    }
    Ui.Info("Executions per step: " + pipeline.ExecutionSummary());
}

static async Task<int> StartWorkerAsync(string workDir, string crashAt)
{
    var psi = new ProcessStartInfo(Environment.ProcessPath!)
    {
        UseShellExecute = false,
        RedirectStandardError = true,   // swallow the FailFast crash dump
    };
    foreach (string arg in new[] { "--worker", workDir, crashAt }) psi.ArgumentList.Add(arg);
    psi.Environment["DOTNET_DbgEnableMiniDump"] = "0";

    using Process worker = Process.Start(psi)!;
    string stderr = await worker.StandardError.ReadToEndAsync();
    await worker.WaitForExitAsync();
    string? reason = stderr.Split('\n').FirstOrDefault(l => l.Contains("Process terminated"))?.Trim();
    if (reason is not null) Ui.Info($"   (worker stderr) {reason}");
    return worker.ExitCode;
}

static string Short(CheckpointInfo? info) => info?.CheckpointId is { } id ? id[..Math.Min(8, id.Length)] : "-";

public sealed record DeadLetter(string SessionId, CheckpointInfo Checkpoint, string Reason);

