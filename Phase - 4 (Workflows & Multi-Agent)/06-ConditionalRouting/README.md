# PHASE 4 · 06 — Conditional routing

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

## What this lesson teaches

- Conditional edges with labels; unlike `AddSwitch`, every matching edge runs.
- `AddFanOutEdge` target selection, returning indexes to notify multiple teams.
- Routing diagrams in Mermaid and Graphviz DOT.
- A production pattern: typed LLM classification, confidence threshold, deterministic routing, and rule-based fallback when the model is unavailable.

The first two demos run offline. The last uses the model configured in `MafStarterChat`; when it is rate-limited, the explicit keyword fallback is used.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\06-ConditionalRouting"
```

Read [Program.cs](./Program.cs) top to bottom; it contains the lesson and numbered demos.
