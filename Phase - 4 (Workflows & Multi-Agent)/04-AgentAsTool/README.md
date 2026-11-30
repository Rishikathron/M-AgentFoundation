# PHASE 4 · 04 — AGENT AS A TOOL (hierarchical / "manager–worker" agents)

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   Wrapping an agent in a KernelFunction / plugin so another agent can call
   it (AgentKernelPluginFactory.CreateFromAgents).

 WHAT CHANGES IN MAF
   • One line: specialistAgent.AsAIFunction() → an AIFunction tool.
   • The orchestrator stays in control (unlike handoff): it calls the
     specialists, reads their answers, and writes the final reply.
   • The agent's Name/Description become the tool name/description, so
     write good descriptions — that is how the orchestrator chooses.

 HANDOFF vs AGENT-AS-TOOL
   Handoff        : control moves to the specialist (it talks to the user).
   Agent-as-tool  : the specialist is a subroutine; the orchestrator answers.

 DEMOS
   1. Inspect the tool generated from an agent (no model call)
   2. An orchestrator delegates to a specialist agent
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\04-AgentAsTool"
```



| | |
|---|---|
| Live model requests (first run) | ~3 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
