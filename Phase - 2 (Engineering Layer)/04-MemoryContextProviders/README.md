# PHASE 2 · 04 — MEMORY WITH CONTEXT PROVIDERS

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   Kernel Memory / ISemanticTextMemory, or manually adding "facts" to the
   system prompt; Whiteboard/Mem0 providers in SK agents.

 WHAT CHANGES IN MAF
   • AIContextProvider = a hook that runs around EVERY agent run:
       ProvideAIContextAsync  (before) → add Instructions / Messages / Tools
       StoreAIContextAsync    (after)  → see request + response, learn facts
   • Attach via ChatClientAgentOptions.AIContextProviders.
   • Built-ins: TextSearchProvider (RAG, Phase 3), ChatHistoryMemoryProvider
     (vector store), Mem0, FileMemoryProvider... — all use this same hook.

 DEMOS
   1. Session A: the user tells the agent about themself
   2. Look inside the long-term memory store (no model call)
   3. Session B (brand new): the agent still knows the user
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 2 (Engineering Layer)\04-MemoryContextProviders"
```



| | |
|---|---|
| Live model requests (first run) | ~3 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
