# PHASE 2 · 03 — CHAT HISTORY MANAGEMENT (reducers / token budgeting)

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   ChatHistoryTruncationReducer / ChatHistorySummarizationReducer,
   await history.ReduceAsync(...).

 WHAT CHANGES IN MAF
   • A ChatHistoryProvider decides where history lives. The default is
     InMemoryChatHistoryProvider (stored inside the AgentSession).
   • Reducers come from Microsoft.Extensions.AI (IChatReducer):
       MessageCountingChatReducer  → keep the last N messages
       SummarizingChatReducer      → summarize old messages with the model
   • Plug a reducer into the provider and the agent applies it automatically.

 DEMOS
   1. MessageCountingChatReducer on its own (no model call)
   2. An agent whose history is trimmed automatically
   3. SummarizingChatReducer — compress old turns into a summary
   4. Export the stored history to JSON (no model call)
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 2 (Engineering Layer)\03-ChatHistoryManagement"
```



| | |
|---|---|
| Live model requests (first run) | ~3 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
