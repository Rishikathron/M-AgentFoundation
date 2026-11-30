# PHASE 4 · 03 — HANDOFF & GROUP CHAT ORCHESTRATION

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   HandoffOrchestration (OrchestrationHandoffs.StartWith(..).Add(..)),
   GroupChatOrchestration + RoundRobinGroupChatManager { MaximumInvocationCount }

 WHAT CHANGES IN MAF
   HANDOFF   AgentWorkflowBuilder.CreateHandoffBuilderWith(triage)
               .WithHandoffs(triage, [expertA, expertB])
               .WithHandoffs([expertA, expertB], triage)  .Build()
             → each agent gets "handoff_to_X" tools; the model decides who
               takes over. Control really MOVES to the other agent.
   GROUP CHAT AgentWorkflowBuilder.CreateGroupChatBuilderWith(
               agents => new RoundRobinGroupChatManager(agents){ MaximumIterationCount })
               .AddParticipants(a, b).Build()
             → a manager picks the next speaker; all share one conversation.

 DEMOS
   1. Handoff: a triage agent routes a question to the right tutor
   2. Group chat: Writer and Critic take turns (round robin, 2 turns)
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\03-HandoffAndGroupChat"
```



| | |
|---|---|
| Live model requests (first run) | ~4 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
