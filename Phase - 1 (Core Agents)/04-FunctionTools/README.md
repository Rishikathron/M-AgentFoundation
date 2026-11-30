# PHASE 1 · 04 — FUNCTION TOOLS

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   [KernelFunction, Description("...")] methods in a plugin class,
   kernel.Plugins.AddFromType<T>(), FunctionChoiceBehavior.Auto().

 WHAT CHANGES IN MAF
   • No plugins/[KernelFunction]. Any .NET method becomes a tool with
     AIFunctionFactory.Create(method). [Description] documents it.
   • Tools are passed to the agent (tools: [...]) — auto function calling is
     ON by default; the agent loops: model → tool → model → ... → answer.
   • Tool calls/results are visible as FunctionCallContent /
     FunctionResultContent inside response.Messages.

 DEMOS
   1. What the model sees: tool name, description, JSON schema (no call)
   2. Invoke a tool directly, like a unit test (no model call)
   3. Let the agent pick and chain tools to answer a question
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 1 (Core Agents)\04-FunctionTools"
```



| | |
|---|---|
| Live model requests (first run) | ~4 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
