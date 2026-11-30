# PHASE 4 · 02 — SEQUENTIAL & CONCURRENT ORCHESTRATION

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   SequentialOrchestration / ConcurrentOrchestration + InProcessRuntime,
   orchestration.InvokeAsync(task, runtime) → result.GetValueAsync().

 WHAT CHANGES IN MAF
   • Orchestrations are just pre-built WORKFLOWS of agent executors:
       AgentWorkflowBuilder.BuildSequential(agents)
       AgentWorkflowBuilder.BuildConcurrent(agents, aggregator?)
   • Run them like any workflow. Agent executors wait for a TurnToken —
     send one to start the agents (emitEvents:true = stream their tokens).
   • Output = List<ChatMessage> (the conversation produced by the agents).
   • Tip: workflow.AsAIAgent() turns a whole workflow into ONE agent.

 DEMOS
   1. Sequential: Writer → Editor (each sees the previous output)
   2. Concurrent: two translators work in parallel on the same input
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\02-SequentialConcurrent"
```



| | |
|---|---|
| Live model requests (first run) | ~4 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
