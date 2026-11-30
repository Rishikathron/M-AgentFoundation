# PHASE 6 · 04 — EVALUATION: AGENT BEHAVIOUR (tools, golden sets, custom)

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   Testing plugins with unit tests; checking FunctionResult manually.

 WHAT CHANGES IN MAF — evaluate the agent's BEHAVIOUR, not just its text:
   • NLP evaluators (BLEU, F1, GLEU) — deterministic, NO model call, compare
     an answer to golden reference answers. Great for CI regression tests.
   • Custom IEvaluator — encode your own business rules (e.g. "the agent
     MUST call GetOrderStatus and MUST mention the order id").
   • ToolCallAccuracyEvaluator / TaskAdherenceEvaluator / IntentResolution —
     LLM-as-judge for agentic behaviour (needs the tool definitions).

 DEMOS
   1. Golden dataset scored with BLEU + F1 (offline)
   2. Run the agent once, then a custom deterministic evaluator on its trace
   3. ToolCallAccuracy (LLM-as-judge) on the same trace
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 6 (Operational Layer)\04-Evaluation-AgentBehavior"
```



| | |
|---|---|
| Live model requests (first run) | ~3 (demo 1 offline) |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
