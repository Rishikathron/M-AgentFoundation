# PHASE 4 · 10 — Dynamic agent selection

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

## What this lesson teaches

- An application-owned agent catalog with stable IDs, capabilities and descriptions.
- Deterministic keyword routing and confidence-gated fallback.
- Optional LLM selection from an allow-list, followed by application-side ID validation before dispatch.
- Why tenant authorization must be enforced by the registry/resolver and never delegated to a prompt.
- Difference from lesson 03: this is runtime selection from a registry, not round-robin chat or model-directed handoff.

The default demo is offline. The model-backed router and selected agents run with `--live`.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\10-DynamicAgentSelection"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\10-DynamicAgentSelection" -- --live
```

Read [Program.cs](./Program.cs) top to bottom; it contains the lesson and numbered demos.
