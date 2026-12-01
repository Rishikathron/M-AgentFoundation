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

## Three levels of memory extraction

| Level | This lesson |
|---|---|
| 1. Deterministic baseline | Regex extracts a few explicit facts; fast, predictable, but brittle to wording. |
| 2. LLM-powered | `--llm-memory` uses `RunAsync<ExtractedMemory>` to extract only the latest user message into a typed record. |
| 3. Production design | Add explicit consent, data minimization, tenant-scoped durable storage, retention/deletion, provenance, and evaluation. The in-memory store here is a teaching stand-in, not production persistence. |

The default run is fully offline. `--live` uses the configured model for the concierge while retaining regex extraction. `--llm-memory` uses the configured model for both the concierge and a separate extraction call on only the latest user message, so it consumes additional quota. Do not send sensitive messages to an untrusted provider. Extracted values are validated and treated as untrusted data when reintroduced into the agent context.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 2 (Engineering Layer)\04-MemoryContextProviders"                         # offline fake + regex baseline
dotnet run --project "Phase - 2 (Engineering Layer)\04-MemoryContextProviders" -- --live              # real concierge + regex baseline
dotnet run --project "Phase - 2 (Engineering Layer)\04-MemoryContextProviders" -- --llm-memory        # real concierge + structured LLM extraction
```

The default uses no model requests. Live calls are cached unless `MAF_NO_CACHE=1` is set.
