# PHASE 4 · 01 — WORKFLOW BASICS (graphs of executors)  · no LLM calls

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   SK Process Framework: KernelProcess, steps (KernelProcessStep), events
   → OnEvent(...).SendEventTo(...).

 WHAT CHANGES IN MAF — Workflows (Microsoft.Agents.AI.Workflows)
   • EXECUTOR = a node. Receives a typed message, returns/sends messages.
       - class : Executor<TIn,TOut> / Executor<TIn>
       - lambda: Func<TIn,TOut>.BindAsExecutor("id")
       - agent : agent.BindAsExecutor()           (Phase 4 · 02)
   • EDGE = how messages flow: AddEdge, conditional edges, AddSwitch,
     AddFanOutEdge (parallel) and AddFanInBarrierEdge (wait for all).
   • Execution runs in SUPER-STEPS (like Pregel): all ready executors run,
     then their messages are delivered, then the next step starts.
   • Outputs: context.YieldOutputAsync(..) → WorkflowOutputEvent.
   • Everything is deterministic code — agents are optional!

 DEMOS
   1. Sequential pipeline: lambda executor → class executor
   2. Conditional routing with a switch
   3. Fan-out / fan-in (parallel analysis + aggregation)
   4. Streaming events, shared state and a Mermaid diagram
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\01-WorkflowBasics"
```



| | |
|---|---|
| Live model requests (first run) | 0 (offline) |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
