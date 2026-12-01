# PHASE 6 · 11 — LLM evaluation harness

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

## What this lesson teaches

Lessons 03 and 04 taught individual **evaluators**. A **harness** is the machinery around them that turns evaluation into a release gate for every prompt or model change:

```
dataset.jsonl → run agent on every case → evaluators → scorecard → gates → baseline / CI exit code
```

The story: v1 of a support agent is in production. Someone "improves" the prompt (v2: shorter, answer from own knowledge). v2 is faster and cheaper, but it skips the refund tool and states a **wrong** refund policy. The harness catches it.

| Demo | Concept |
|---|---|
| 1 | A test case (`dataset.jsonl`) + one custom `IEvaluator` + `TestCaseContext : EvaluationContext` |
| 2 | Batch run with bounded parallelism; several evaluators + `F1Evaluator` vs a reference answer |
| 3 | Scorecard (pass rates, p95 latency, tokens) + quality gates → save `eval-results/baseline.json` |
| 4 | Candidate v2 vs baseline: metric deltas and **regressed cases** (passed before, fail now) |
| 5 | Markdown + JSON report (`eval-results/report-v2.md`), CI exit code with `--ci` |
| 6 | Optional LLM-as-judge (`RelevanceEvaluator`) with `--judge` |

Files:
- [Harness.cs](./Harness.cs): the reusable harness.
- [Program.cs](./Program.cs): the demos, prompt versions and simulated model.
- [dataset.jsonl](./dataset.jsonl): the test cases.

## What is and is not being evaluated

- **Default/offline mode:** `SimulatedModel` deliberately produces repeatable v1/v2 behavior so the harness, scorecard, regression detection, and CI gate can be studied without quota. It does **not** evaluate real LLM reasoning.
- **`--live`:** runs the support agent with the configured model against the same dataset. Outputs may vary and use provider quota.
- **`--judge`:** adds a separate LLM-as-judge call for a small sample. It is not a replacement for task-specific checks, and it can be wrong.
- **Production level:** use representative, versioned data; combine deterministic safety/task metrics with sampled judge evaluation; calibrate thresholds against human review and monitor drift.

## Lessons the output teaches

- v2's **F1 went up** while correctness went down. Similarity metrics alone are misleading; combine them with task checks (tool use, required facts, safety).
- Safety gates are zero-tolerance (`No forbidden content ≥ 1.00`).
- Deterministic evaluators gate every PR (fast, free). LLM judges run on a sample or nightly.
- Grow the dataset from real production failures. Every bug becomes a test case.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 6 (Operational Layer)\11-EvaluationHarness"              # offline, simulated model
dotnet run --project "Phase - 6 (Operational Layer)\11-EvaluationHarness" -- --ci      # exit code 1 when the candidate fails
dotnet run --project "Phase - 6 (Operational Layer)\11-EvaluationHarness" -- --live --judge   # real model + LLM judge (uses quota)
```
