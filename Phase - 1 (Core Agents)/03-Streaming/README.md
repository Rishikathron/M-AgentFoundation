# PHASE 1 · 03 — STREAMING

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   await foreach (var chunk in chat.GetStreamingChatMessageContentsAsync(..))
   await foreach (var item in agent.InvokeStreamingAsync(..))

 WHAT CHANGES IN MAF
   • agent.RunStreamingAsync(...) → IAsyncEnumerable<AgentResponseUpdate>.
   • Each update has Text, Contents (text, tool calls, usage...), AuthorName.
   • Updates can be merged into a normal AgentResponse with ToAgentResponse().
   • Sessions work exactly the same as with RunAsync.

 DEMOS
   1. Stream tokens to the console + measure time-to-first-token
   2. Merge the collected updates into a single AgentResponse (no model call)
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 1 (Core Agents)\03-Streaming"
```



| | |
|---|---|
| Live model requests (first run) | ~2 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
