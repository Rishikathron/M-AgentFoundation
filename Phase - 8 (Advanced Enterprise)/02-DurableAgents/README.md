# Phase 8 · 02 — Durable Agents (Durable Task Scheduler)

> Part of the MAF learning path. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

[Phase 8 · 01](../01-CrashRecovery) built crash recovery **by hand**: checkpoints, a supervisor, and asking "where was I?".
The **Durable Task extension** (`Microsoft.Agents.AI.DurableTask`) gives you all of that from a scheduler:
- agent conversations are stored as durable entities
- orchestrations are replayed after failures
- any worker can pick up the work

## What this lesson teaches

| Demo | Concept | Key API |
|---|---|---|
| 1 | **Durable agent session**: the history lives in the scheduler, not in RAM | `services.ConfigureDurableAgents(o => o.AddAIAgent(agent, timeToLive))`, `GetDurableAgentProxy("name")` |
| 2 | Session **survives a host restart**: the caller keeps only the session id | `SerializeSessionAsync` → new host → `DeserializeSessionAsync` |
| 3 | **Orchestration chaining** (writer → editor), replay-safe | `AddOrchestratorFunc`, `context.GetAgent("Writer").RunAsync(...)` |
| 4 | **Parallel fan-out / fan-in** of three reviewer agents | `Task.WhenAll` inside the orchestration |
| 5 | **Human-in-the-loop** (waits days without holding a thread) + **retry policy** on a flaky activity | `WaitForExternalEvent<T>(name, timeout)`, `SetCustomStatus`, `client.RaiseEventAsync`, `TaskOptions.FromRetryPolicy` |
| 6 | **Distributed recovery**: worker 1 dies mid-step, worker 2 finishes. Finished activities are replayed, not re-run | the same task hub, a new worker |

```
 caller ──▶ DurableTaskClient ──▶  Durable Task Scheduler  ◀── worker 1 (💥)
                                   (history, entities,     ◀── worker 2  … N
                                    timers, events)
```

## Run

```powershell
docker run -d --name maf-dts -p 8080:8080 -p 8082:8082 mcr.microsoft.com/dts/dts-emulator:latest
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 8 (Advanced Enterprise)\02-DurableAgents"
dotnet run --project "Phase - 8 (Advanced Enterprise)\02-DurableAgents" -- --live
```

- Open the dashboard at **http://localhost:8082** to inspect orchestrations, their history, and agent entities.
- The default uses scripted agents so the durability mechanics are repeatable and free. `--live` runs the concierge, writer, editor and reviewers against the configured model; those calls consume provider quota and their outputs can vary. The retryable activity and worker-failure scenario remain deterministic infrastructure demonstrations.
- Override the scheduler with `DURABLE_TASK_SCHEDULER_CONNECTION_STRING`.

## Rules of orchestration code

Orchestrations are **replayed** from history, so their code must be deterministic:

- No `DateTime.Now`, `Guid.NewGuid()`, `Random`, or direct HTTP/DB calls. Use `context.CurrentUtcDateTime` and `context.NewGuid()`, and do I/O in **activities**.
- Agent calls via `context.GetAgent(...)` and activity calls are durable steps. Their results are recorded and replayed.
- Activities can run more than once (at-least-once), so make them **idempotent** ([Phase 8 · 01](../01-CrashRecovery), Demo 2).

## Production notes

| Concern | Recommendation |
|---|---|
| Scheduler | **Azure Durable Task Scheduler** (managed) in production. Connection string `Endpoint=https://<name>.durabletask.io;TaskHub=<hub>;Authentication=ManagedIdentity` |
| Hosting | Any .NET host: ASP.NET Core / containers (Phase 7), or Azure Functions with `Microsoft.Agents.AI.Hosting.AzureFunctions` (adds HTTP endpoints per agent automatically) |
| Scaling | Add more workers on the same task hub; the scheduler distributes the work |
| Session lifetime | `timeToLive` on `AddAIAgent` cleans up idle conversations |
| Long waits | `WaitForExternalEvent` + timeout, or `context.CreateTimer`. No compute is billed while waiting |
| Versioning | Do not change orchestration code that has in-flight instances. Version by orchestration name (`ReportV2`) |
| Observability | Dashboard + OpenTelemetry (Phase 6 · 01); `SetCustomStatus` for UI progress |
