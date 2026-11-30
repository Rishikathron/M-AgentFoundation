# PHASE 2 · 01 — MIDDLEWARE (the MAF version of SK filters)

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   IFunctionInvocationFilter, IPromptRenderFilter,
   IAutoFunctionInvocationFilter → kernel.FunctionInvocationFilters.Add(..)

 WHAT CHANGES IN MAF — three pipelines, all "Russian doll" style:
   1. AGENT RUN middleware      agent.AsBuilder().Use(runFunc, streamingFunc)
        sees the whole run: input messages → final AgentResponse.
   2. FUNCTION middleware       agent.AsBuilder().Use((agent, ctx, next, ct))
        wraps every tool call (≈ IAutoFunctionInvocationFilter).
   3. CHAT CLIENT middleware    chatClient.AsBuilder().Use(...)
        wraps every raw model request (a run with tools = several requests).
   Each layer can inspect, modify, short-circuit or time the call.

 DEMOS
   1. All three layers on one run — watch the order of the log lines
   2. Short-circuit: middleware answers without calling the model (no call)
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 2 (Engineering Layer)\01-Middleware"
```



| | |
|---|---|
| Live model requests (first run) | ~3 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
