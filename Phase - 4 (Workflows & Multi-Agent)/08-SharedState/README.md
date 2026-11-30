# PHASE 4 · 08 — Shared state and isolation

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

## What this lesson teaches

- Default/private scope vs named shared scopes.
- Queued state writes become visible after the current super-step.
- `ReadOrInitStateAsync`, key inspection and the typed `StatefulExecutor<TState,TInput>`.
- Why executor instance fields can leak between runs and how run state or a factory binding isolates state.

All three demos run offline. The run-isolation demo deliberately contrasts a shared instance (counts 1, 2, 3) with per-run state and fresh factory-created executors (1, 1, 1).

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\08-SharedState"
```

Read [Program.cs](./Program.cs) top to bottom; it contains the lesson and numbered demos.
