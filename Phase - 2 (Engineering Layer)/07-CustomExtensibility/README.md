# PHASE 2 · 07 — Custom extensibility: chat clients, context providers, agents

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

## What this lesson teaches

MAF has four extension points. The demos go from the smallest to the biggest.

| Demo | Extension point | SK equivalent | Typical use |
|---|---|---|---|
| 1 | `DelegatingChatClient` + `builder.UseXxx()` | Custom `IChatCompletionService` decorator / filters | Logging, usage metering, caching, retries |
| 2 | `AIContextProvider` | Plugins selected per call / memory | Pick tools or inject memory dynamically per request |
| 3 | `DelegatingAIAgent` | Wrapping a `ChatCompletionAgent` | Validate or retry the answer, enforce output policy |
| 4 | `AIAgent` from scratch | Custom `Agent` subclass | Rule/FAQ bots, remote agents, non-LLM agents that still work in workflows and can be used as tools (`AsAIFunction`) |

All demos are **offline** and use the `ScriptedChatClient` fake LLM.

## Key ideas

- Pick the lowest layer that solves the problem. Chat client is for "every model call", context provider for "every agent run", agent for "a new kind of agent".
- Custom agents must implement session create/serialize/deserialize, so they survive persistence and hosting.
- Session `StateBag` values must be JSON-serializable reference types, such as a record.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 2 (Engineering Layer)\07-CustomExtensibility"
```

Read [Program.cs](./Program.cs) top to bottom.
