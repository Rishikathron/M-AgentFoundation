# Phase 8 · 01 — Crash Recovery

> Part of the MAF learning path. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

[Phase 4 · 05](../../Phase%20-%204%20(Workflows%20&%20Multi-Agent)/05-WorkflowCheckpointHITL) showed that a workflow **can** be checkpointed.
This lesson covers what production adds on top: resuming after failures, surviving a **killed process**, avoiding **double side effects**, and handling steps that **never** succeed.

## What this lesson teaches

| Demo | Concept | Key API / pattern |
|---|---|---|
| 1 | A step throws → continue from the last good state; finished steps are **not** re-run | `manager.GetLatestCheckpointAsync(sessionId)` + `InProcessExecution.ResumeStreamingAsync` |
| 2 | Checkpoints are written **after** a super-step, so a step can run twice (at-least-once). Idempotency keys prevent double charges | `ledger.RecordOnce(key, …)`, provider-side `Idempotency-Key` |
| 3 | **Real crash**: a child process dies via `Environment.FailFast`; a supervisor restarts it, and it resumes from the checkpoint files on disk | `FileSystemJsonCheckpointStore`, session id = the only state the restarted process needs |
| 4 | Poison step: retry budget + exponential backoff → dead-letter (with checkpoint id) → operator fixes the cause → replay | dead-letter record `(sessionId, CheckpointInfo, reason)` |

```
Validate ──▶ Reserve ──▶ Charge ──▶ Ship        checkpoint after every super-step
                           │
                           💥 crash here (after the charge, before the checkpoint)
                           → resume re-runs Charge → idempotency key says "already done"
```

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 8 (Advanced Enterprise)\01-CrashRecovery"
```

Fully offline; no LLM or Docker needed. Demo 3 starts the same exe again with `--worker <dir> <crashAt>`.

## Production notes

- **Who is the supervisor?** Kubernetes restarts pods, Azure Container Apps and Windows services restart processes, and queue consumers get redelivered messages. The worker only needs the **session id** to find its latest checkpoint.
- **Durable checkpoint storage.** Local disk vanishes with the container. Use shared storage (Azure Blob / Cosmos DB / a database) via a custom `JsonCheckpointStore`, or use the Durable Task extension ([Phase 8 · 02](../02-DurableAgents)), which handles storage, replay and restarts for you.
- **At-least-once is the rule.** Every side effect (payment, email, ticket, DB write) needs an idempotency key derived from business data (`orderId:charge`), never from a random GUID created inside the step.
- **Classify failures.** Retry transient ones (`HttpRequestException`, 429/503) with backoff (see [Phase 6 · 07 Reliability](../../Phase%20-%206%20(Operational%20Layer)/07-Reliability)). Dead-letter permanent ones quickly, and alert someone.
- **Agents inside workflows** follow the same rules: an LLM call that already happened may run again after a resume, so keep tools idempotent.
- **Hosted agents:** Foundry's Responses host has `FoundryResponsesOptions.ResilientBackground` for background responses that survive host restarts ([Phase 7 · 04](../../Phase%20-%207%20(Hosting%20&%20Deployment)/04-FoundryHostedAgents)).
