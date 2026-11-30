# PHASE 2 · 05 — HUMAN IN THE LOOP (tool approvals)

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   An IAutoFunctionInvocationFilter that asks the user, then either calls
   next(context) or sets context.Terminate / a custom result.

 WHAT CHANGES IN MAF
   • Wrap a sensitive tool: new ApprovalRequiredAIFunction(tool).
   • When the model wants to call it, the run STOPS and the response contains
     a ToolApprovalRequestContent (what tool, which arguments).
   • Your app asks a human (UI, Teams, email...). Then you send
     request.CreateResponse(approved, reason) back in the SAME session.
   • Works across processes: serialize the session while waiting.

 DEMOS
   1. The agent asks for approval before transferring money
   2. A (simulated) human approves → the agent completes the task
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 2 (Engineering Layer)\05-HumanInTheLoop"
```



| | |
|---|---|
| Live model requests (first run) | ~3 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
