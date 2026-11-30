# PHASE 6 · 03 — EVALUATION: RESPONSE QUALITY (LLM-as-judge + reports)

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   SK had no built-in evaluation story — you hand-rolled "ask another model
   to grade the answer" prompts or used Azure AI Foundry / promptflow.

 WHAT CHANGES IN MAF — Microsoft.Extensions.AI.Evaluation (works with ANY
 IChatClient / agent):
   IEvaluator                     → grades (messages, response) → metrics
   RelevanceEvaluator, CoherenceEvaluator, FluencyEvaluator,
   GroundednessEvaluator(+ GroundednessEvaluatorContext), CompletenessEval…
   ChatConfiguration              → which model is the JUDGE
   NumericMetric 1-5 + Interpretation (Rating, Failed)
   DiskBasedReportingConfiguration → stores results + caches judge calls
   HtmlReportWriter               → a shareable HTML dashboard
   (CLI: dotnet tool install Microsoft.Extensions.AI.Evaluation.Console)

 DEMOS
   1. Evaluate one answer for Relevance (quick, in-memory)
   2. Groundedness: is the answer supported by the retrieved context?
   3. Reporting: scenario runs stored on disk + HTML report
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 6 (Operational Layer)\03-Evaluation-Quality"
```



| | |
|---|---|
| Live model requests (first run) | ~3 (answer + judge calls) |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
