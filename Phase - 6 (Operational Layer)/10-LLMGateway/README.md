# PHASE 6 · 10 — LLM gateway

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

## What this lesson teaches

An **LLM gateway** is one internal service that every app calls instead of calling providers directly. It speaks the OpenAI API, so any SDK or MAF agent works by changing only the endpoint and key. Real products include Azure API Management AI Gateway, LiteLLM, Portkey and Kong AI Gateway.

This lesson assembles lessons 07–09 (reliability, rate limits/cost, caching) into a running ASP.NET Core service.

```
app / agent ──Bearer vk-…──►  ① auth  ② model policy  ③ rate limit  ④ budget  ⑤ cache  ⑥ route+fallback  ⑦ meter ──► providers
                                          (all shared state in Redis → many gateway replicas)
```

| Demo | Shows |
|---|---|
| 1 | Raw HTTP against `POST /v1/chat/completions`: alias `fast` → real model, gateway headers |
| 2 | A MAF agent via `OpenAIClient` with `Endpoint = gateway`, virtual key, model alias |
| 3 | Redis exact-match cache, scoped per tenant (`x-gateway-cache: HIT`) |
| 4 | Virtual keys: 401 for an unknown key, 403 for a model the plan does not include, `/v1/models` per key |
| 5 | Per-tenant requests-per-minute in Redis → 429 + `Retry-After` |
| 6 | Alias `smart` = [primary → fallback]; primary outage → served by the fallback model |
| 7 | Spend per tenant in Redis (`/admin/spend/{tenant}`), budget exhausted → 402 |

Files:
- [Gateway.cs](./Gateway.cs): the pipeline, virtual keys, routes and the OpenAI wire format.
- [Program.cs](./Program.cs): the endpoints and demos.

## Run

```powershell
docker run -d --name maf-redis -p 6379:6379 redis:7-alpine
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 6 (Operational Layer)\10-LLMGateway"               # offline fake upstream models
dotnet run --project "Phase - 6 (Operational Layer)\10-LLMGateway" -- --live     # real OpenRouter models upstream
dotnet run --project "Phase - 6 (Operational Layer)\10-LLMGateway" -- --serve    # gateway only on http://127.0.0.1:5199
```

## What production gateways add

- SSE streaming and full tool-calling/multimodal passthrough. This teaching gateway handles text chat only.
- Keys stored hashed in a database or Key Vault, with rotation and Entra ID auth instead of static keys.
- Token-based limits (TPM) and sliding windows (Lua scripts in Redis).
- Content safety and PII redaction on the way in and out (Phase 6 · 02).
- OpenTelemetry traces and metrics for every request (Phase 6 · 01), with prompts logged only where policy allows.
