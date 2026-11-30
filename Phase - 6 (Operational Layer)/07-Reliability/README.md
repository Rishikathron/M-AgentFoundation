# PHASE 6 · 07 — Reliability: timeouts, retries, circuit breakers, fallback

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

## What this lesson teaches

LLM providers return 429s, 5xx errors and slow answers every day. Reliability goes **around the `IChatClient`**, so every agent, tool loop and workflow built on it inherits the behaviour.

| Demo | Pattern | Key point |
|---|---|---|
| 1 | Timeout | Pass a `CancellationToken` with a deadline to `agent.RunAsync` |
| 2 | Retry by hand | Exponential backoff + jitter, honour the server's `Retry-After`, retry only transient errors (429/5xx) |
| 3 | Polly retry | `ResiliencePipelineBuilder().AddRetry(...).AddTimeout(...)` inside a `DelegatingChatClient` |
| 4 | Circuit breaker | When the provider is down, fail fast instead of piling on |
| 5 | Model fallback | Primary fails → `AI:FallbackModel` answers |
| 6 | Full pipeline | `fallback( totalTimeout( retry( breaker( attemptTimeout( model )))))` |

All demos are offline. A `ScriptedChatClient` fails on purpose.

## Production notes

- Do **not** retry 400/401/403. Only 429, 5xx and timeouts.
- The OpenAI SDK already retries 429/5xx (3 times by default). Stacking your own retries multiplies the calls. Pick one layer.
- Streaming cannot be retried transparently once tokens have reached the user.
- Fallback models answer differently. Log which model served each request (Phase 6 · 01 Observability).
- `Microsoft.Extensions.Http.Resilience` (`AddStandardResilienceHandler`) gives the same protection at the `HttpClient` level.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 6 (Operational Layer)\07-Reliability"
```

Read [Program.cs](./Program.cs) top to bottom.
