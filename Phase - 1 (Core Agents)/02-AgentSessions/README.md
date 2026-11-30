# PHASE 1 · 02 — AGENT SESSIONS (multi-turn conversations)

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   ChatHistory history = new(); history.AddUserMessage(...);
   or AgentThread / ChatHistoryAgentThread for agents.

 WHAT CHANGES IN MAF
   • An AgentSession holds the conversation state for ONE conversation.
   • You never add messages yourself — pass the session to RunAsync and the
     agent stores the user + assistant messages in it.
   • Sessions are serializable (JSON) → persist them in a DB / file / cache
     and resume the conversation later, even in another process.

 DEMOS
   1. Start a conversation in a session
   2. Serialize the session to JSON and restore it (no model call)
   3. Continue the conversation in the restored session
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 1 (Core Agents)\02-AgentSessions"
```



| | |
|---|---|
| Live model requests (first run) | ~3 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
