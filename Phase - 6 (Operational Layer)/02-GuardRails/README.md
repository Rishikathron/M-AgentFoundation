# PHASE 6 · 02 — GUARDRAILS (input / output / tool safety with middleware)

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   IPromptRenderFilter to sanitize prompts, IFunctionInvocationFilter to
   block/inspect results, Azure AI Content Safety called from a filter.

 WHAT CHANGES IN MAF — guardrails are simply middleware layers:
   ┌ input guard   (agent-run middleware)  block injection / off-topic
   ├ PII redaction (agent-run middleware)  mask emails / cards BEFORE model
   ├ tool guard    (function middleware)   validate tool arguments
   └ output guard  (agent-run middleware)  scan the answer before the user
   In production, swap the regexes for Azure AI Content Safety / Prompt
   Shields / Presidio — the plumbing stays identical.

 DEMOS
   1. Input guard blocks prompt injection & off-topic requests (no model call)
   2. PII is redacted before the model and in the answer
   3. Tool guard rejects a dangerous argument (no model call, direct invoke)
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 6 (Operational Layer)\02-GuardRails"
```



| | |
|---|---|
| Live model requests (first run) | 1 (demos 1 & 3 offline) |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
