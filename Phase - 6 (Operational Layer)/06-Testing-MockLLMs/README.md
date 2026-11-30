# PHASE 6 · 06 — Testing agents with mock LLMs

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

This lesson is a real **xUnit v3 test project**. The "production" code is in [App/SupportApp.cs](./App/SupportApp.cs): a support agent with two tools, a guardrail middleware, and an HTTP API. The tests in [Tests/](./Tests/) go from easy to hard.

## The key idea

`ChatClientAgent` only talks to `IChatClient`. In tests you pass a **fake model** ([ScriptedChatClient](../../Shared/MafLearning.Shared/ScriptedChatClient.cs)) instead of OpenAI. The agent, tools, middleware, sessions and HTTP pipeline are all real; only the model is scripted. Tests become deterministic, free, offline and fast.

In Semantic Kernel you would mock `IChatCompletionService` and register it in the `Kernel`. In MAF you pass a fake `IChatClient` to `AsAIAgent(...)` or register it in DI.

## Test levels

| File | Level | What it tests | Technique |
|---|---|---|---|
| [L1_ToolTests](./Tests/L1_ToolTests.cs) | 1 | Tools as plain C# (validation, not-found, date boundaries) | No model at all; `FakeTimeProvider` |
| [L2_AgentWithFakeModelTests](./Tests/L2_AgentWithFakeModelTests.cs) | 2 | Agent returns model text; what the agent **sends** (instructions, tools, user text); usage | `ScriptedChatClient.Requests` |
| [L3_ToolCallingTests](./Tests/L3_ToolCallingTests.cs) | 3 | The tool loop: model asks for a tool → tool runs → result goes back → final answer; hallucinated tool names | Scripted `CallTool(...)` then `Reply(...)` |
| [L4_GuardrailAndSessionTests](./Tests/L4_GuardrailAndSessionTests.cs) | 4 | Injection blocked with **0 model calls**; sessions send history | Middleware + `AgentSession` |
| [L5_FailureTests](./Tests/L5_FailureTests.cs) | 5 | Provider 503, slow model + timeout, 429 then success | Fake model that throws or delays |
| [L6_HttpApiTests](./Tests/L6_HttpApiTests.cs) | 6 | Full ASP.NET Core API in memory: 200, 400, 404, session continuity | `UseTestServer()` + `GetTestClient()` |
| [L7_LiveModelTests](./Tests/L7_LiveModelTests.cs) | 7 | Real model smoke tests: behaviour, not exact text | Skipped unless `MAF_LIVE_TESTS=1`; `[Trait("Category","Live")]` |

## Production rules of thumb

- **Test pyramid for agents:** lots of tool and fake-model tests (every PR), a few integration tests (every PR), and a handful of live smoke tests plus the eval harness ([Phase 6 · 11](../11-EvaluationHarness/README.md)) nightly.
- Never assert exact LLM wording in live tests. Assert tool calls, key facts, and absence of forbidden content.
- Treat tool arguments as untrusted input. Unit-test the validation.
- Inject `TimeProvider`, repositories and `IChatClient`. Anything injected can be faked.
- Assert on **cost too**: a guardrail or validation failure should mean `CallCount == 0`.

## Run

xUnit v3 runs on Microsoft.Testing.Platform. The [global.json](./global.json) in this folder opts `dotnet test` into it, so run the commands **from this folder**:

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework\Phase - 6 (Operational Layer)\06-Testing-MockLLMs"
dotnet test                                                    # 28 pass, 2 live tests skipped
dotnet test --filter-class "SupportApp.Tests.L3_ToolCallingTests"   # one level only
dotnet test --filter-not-trait "Category=Live"                 # what CI runs on every PR
$env:MAF_LIVE_TESTS = "1"; dotnet test --filter-trait "Category=Live"   # real model (uses quota)
```

Test Explorer in VS Code / Visual Studio also discovers these tests.
