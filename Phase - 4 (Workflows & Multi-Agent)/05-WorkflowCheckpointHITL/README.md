# PHASE 4 · 05 — WORKFLOW CHECKPOINTS + HUMAN IN THE LOOP  · no LLM calls

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   SK Process: external events (ProcessStepEvents / EmitExternalEvent) and
   process state persisted by a process runtime (Dapr / Orleans).

 WHAT CHANGES IN MAF
   • RequestPort<TRequest,TResponse> = a node that asks the OUTSIDE world.
     The workflow emits a RequestInfoEvent and pauses until you call
     run.SendResponseAsync(request.CreateResponse(answer)).
   • CheckpointManager saves the whole workflow state after every super-step
     (executor state, shared state, pending messages and requests).
       CheckpointManager.CreateInMemory()  or
       CheckpointManager.CreateJson(new FileSystemJsonCheckpointStore(dir))
   • ResumeStreamingAsync(workflow, checkpoint, manager) continues later —
     even in a new process, days later (manager approval, long jobs, ...).

 DEMOS
   1. Expense approval: workflow pauses, the "manager" answers, it finishes
   2. Durable pause: stop while waiting → "restart" → resume from disk
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\05-WorkflowCheckpointHITL"
```



| | |
|---|---|
| Live model requests (first run) | 0 (offline) |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
