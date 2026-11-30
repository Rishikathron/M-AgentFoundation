# PHASE 2 · 02 — DEPENDENCY INJECTION

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   services.AddKernel(); services.AddOpenAIChatCompletion(...);
   plugins with constructor-injected services, kernel.Plugins.AddFromType<T>.

 WHAT CHANGES IN MAF
   • Agents are plain objects → register them like any other service.
   • Register IChatClient once; build agents from it in factories.
   • Tool classes get their dependencies through the constructor; their
     methods become tools with AIFunctionFactory.Create(instance.Method).
   • Keyed services = several named agents in one container.

 DEMOS
   1. Build the container and resolve keyed agents (no model call)
   2. An agent whose tool uses an injected repository
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 2 (Engineering Layer)\02-DependencyInjection"
```



| | |
|---|---|
| Live model requests (first run) | ~2 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
