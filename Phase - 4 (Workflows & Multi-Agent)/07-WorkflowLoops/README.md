# PHASE 4 · 07 — Workflow loops

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

## What this lesson teaches

- Workflow cycles are ordinary back-edges; each loop trip advances a super-step.
- Per-run, checkpointable loop counters use workflow state, not executor fields.
- Natural completion vs. `RequestHaltAsync` and a mandatory maximum-iteration guard.
- A reflection pattern with writer/critic agents, deterministic checks before judge-model calls, and a hard maximum-round limit. This bounds the number of model calls; it is not a strict dollar/token budget.

The binary-search example is a deterministic workflow-mechanics baseline, not an LLM reasoning demo. The model-backed writer/critic loop is genuine LLM-driven reflection and is opt-in because it uses the configured model.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\07-WorkflowLoops"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\07-WorkflowLoops" -- --live
```

Read [Program.cs](./Program.cs) top to bottom; it contains the lesson and numbered demos.
