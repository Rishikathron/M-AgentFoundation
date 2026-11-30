# PHASE 6 · 08 — Rate limiting & cost tracking

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

## What this lesson teaches

Meter every model call, limit per user/tenant, and enforce budgets **before** a request reaches the provider.

| Demo | Concept | Building block |
|---|---|---|
| 1 | Token usage → cost | `AgentResponse.Usage` + a price table (USD per 1M tokens) |
| 2 | Cost ledger per tenant/user/model | `CostTrackingChatClient : DelegatingChatClient` |
| 3 | Requests-per-minute per user | `PartitionedRateLimiter` + `TokenBucketRateLimiter` |
| 4 | Tokens-per-minute | One request takes *N* permits (estimated tokens) |
| 5 | Max in-flight calls | `ConcurrencyLimiter` (queue instead of fail) |
| 6 | Budgets | Downgrade to a cheaper model at 80%, block at 100% |

All demos are offline. The fake LLM reports token counts of about one token per 4 characters.

## Production notes

- The caller identity (`Caller` here) comes from the authenticated request (Phase 2 · 06), never from the prompt.
- In-memory limiters only work for **one** instance. With several replicas, keep counters in Redis. See the gateway in Phase 6 · 10, which uses Redis.
- The budget is checked *before* each call, so the last call can overshoot slightly (101% in demo 6). Reserve the estimated cost up front if you need a hard cap.
- Export the ledger as OpenTelemetry metrics (`gen_ai.client.token.usage`) or store it in a database for chargeback.
- ASP.NET Core has `app.UseRateLimiter()` with the same limiter types for HTTP endpoints.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 6 (Operational Layer)\08-RateLimiting-CostTracking"
```

Read [Program.cs](./Program.cs) top to bottom.
