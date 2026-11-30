# PHASE 6 · 01 — OBSERVABILITY (OpenTelemetry traces + metrics)

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   AppContext.SetSwitch("Microsoft.SemanticKernel.Experimental.GenAI...")
   + TracerProvider.AddSource("Microsoft.SemanticKernel*").

 WHAT CHANGES IN MAF — opt-in middleware, OpenTelemetry GenAI conventions:
   agent.AsBuilder().UseOpenTelemetry(sourceName)       → invoke_agent span
   chatClient.AsBuilder().UseOpenTelemetry(sourceName)  → chat span + tokens
   (tools get execute_tool spans automatically)
   EnableSensitiveData = true  → prompts/responses recorded (DEV ONLY!)
   Export anywhere: console, OTLP → Aspire Dashboard, Azure Monitor, Jaeger.

 DEMOS
   1. Trace tree of one agent run with a tool call
   2. GenAI metrics (token usage, operation duration) via a MeterListener
   Tip: set MAF_OTEL_CONSOLE=1 to also see the raw OpenTelemetry console dump.
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 6 (Operational Layer)\01-Observability"
```



| | |
|---|---|
| Live model requests (first run) | ~2 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
