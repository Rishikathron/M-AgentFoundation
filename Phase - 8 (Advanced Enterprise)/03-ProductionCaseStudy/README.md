# Phase 8 · 03 — Capstone: a production-ready support agent

> Part of the MAF learning path. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

**Package status:** the MAF hosting integration uses `Microsoft.Agents.AI.Hosting` `1.28.0-preview.261106.1`. It is preview; pin the version and revalidate on upgrades.

Every earlier lesson taught **one** concern on its own. This capstone puts them together in **one ASP.NET Core service**, the way a real multi-tenant SaaS agent is built.

It is a customer-support agent that looks up orders and issues refunds for several companies (tenants). The tenants share the same servers, but each has its own:
- data
- permissions
- rate limits
- budget

## Architecture

```
 HTTP client ──X-Api-Key──▶ ┌──────────────────────────── ASP.NET Core (SupportService.cs) ───────────────────────────┐
                            │ exception handler (problem+json) → authentication (tenant claims) → rate limiter (per tenant) │
                            │                                                                                                  │
                            │  POST /api/chat ─▶ AIHostAgent ── session store ──────────────▶ Redis (sessions, per tenant key)  │
                            │                      │                                                                           │
                            │                      ▼ SupportAgent (per request, per tenant)                                   │
                            │       input guard ─▶ ChatClientAgent ─▶ output guard (PII redaction)                            │
                            │                      │   tools: get_order [+ refund_order if permitted]                          │
                            │                      │   function middleware: permission re-check + audit                      │
                            │                      ▼                                                                           │
                            │       OpenTelemetry ─▶ UsageMeter (budget check + cost) ─▶ FallbackChatClient                  │
                            │                                         │                    ├─▶ primary model                    │
                            │                                         ▼                    └─▶ backup model (on failure)        │
                            │                                Redis (usage per tenant/month)                                     │
                            └──────────────────────────────── /health/live · /health/ready (Redis) ─────────────────────────────┘
```

## Where each production concern lives

| Concern | File | Learned first in |
|---|---|---|
| Authentication: API key → tenant claims (constant-time compare) | [Security.cs](Security.cs) | P2·06 Security |
| Authorization: least-privilege tools, removed from the model when not permitted, re-checked at call time | [SupportAgent.cs](SupportAgent.cs) | P2·06 Security & tenant isolation |
| Tenant isolation: tenant-scoped tools, tenant in every session key, tenant-filtered audit | [SupportAgent.cs](SupportAgent.cs), [SupportService.cs](SupportService.cs) | P2·06 |
| Guardrails: prompt-injection block (0 tokens spent), PII redaction, input length limit | [SupportAgent.cs](SupportAgent.cs) | P6·02 GuardRails |
| Durable sessions in Redis, shared by all instances | [SupportAgent.cs](SupportAgent.cs) `RedisAgentSessionStore` | P7·02 Sessions & scaling |
| Automatic model fallback + timeout | [ModelPipeline.cs](ModelPipeline.cs) `FallbackChatClient` | P6·10 LLM gateway, P6·07 Reliability |
| Per-tenant rate limit with `Retry-After` | [SupportService.cs](SupportService.cs) | P6·08 Rate limiting |
| Token budget (402) + cost tracking per tenant and month | [ModelPipeline.cs](ModelPipeline.cs) `UsageMeter`, `UsageStore` | P6·08 Cost tracking |
| OpenTelemetry traces: HTTP → agent → chat → tool | [SupportService.cs](SupportService.cs) | P6·01 Observability |
| Health checks, structured JSON logs, RFC 7807 errors | [SupportService.cs](SupportService.cs) | P7·01 ASP.NET Core hosting |

## What the verify run shows

| Demo | What you see |
|---|---|
| 1 | Health is 200. A missing or wrong key gets 401. A normal chat works. |
| 2 | Conversation memory works. Fabrikam re-uses Contoso's conversation id and gets a **fresh** session, and it can't read Contoso's order. The tenant appears in every Redis key. |
| 3 | Basic plan: no refund tool exists. Premium: the refund works and is audited. |
| 4 | An injection is blocked before the model is called. An e-mail address is redacted. A 5,000-character message gets 400. |
| 5 | Chaos switch: the primary model is down → the backup answers, at a different cost. |
| 6 | A burst gets 429 with `Retry-After`. The trial tenant gets 402 once the budget is spent. A usage and cost table per tenant. |
| 7 | The span tree for one request (see below). |

```
└ POST /api/chat
   └ invoke_agent support
      └ chat primary-model        (asks for the tool)
      └ execute_tool get_order
      └ chat primary-model        (writes the answer)
```

## Run

You need Redis:

```powershell
docker run -d --name maf-redis -p 6379:6379 redis:7-alpine
```

**Verify mode.** This starts the service on a random port, runs all 7 demos over real HTTP, and then deletes its Redis keys:

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 8 (Advanced Enterprise)\03-ProductionCaseStudy"
```

**Serve mode.** This runs on http://localhost:5800. Then open [requests.http](requests.http) in VS Code (REST Client) or Visual Studio:

```powershell
dotnet run --project "Phase - 8 (Advanced Enterprise)\03-ProductionCaseStudy" -- --serve
```

Options:
- `--live` uses real models, from `Config.Model` with `Config.FallbackModel` as the backup, instead of the offline fakes.
- Set `OTEL_EXPORTER_OTLP_ENDPOINT` (for example, the Aspire dashboard at `http://localhost:4317`) to export traces.

## From capstone to real production — checklist

This lesson keeps things small so you can read it in one sitting. Before going live, swap in:

- [ ] **Identity**: Entra ID / OAuth2 JWT bearer (`AddJwtBearer`) instead of static API keys. If you keep API keys, store only **hashes** and keep secrets in **Key Vault**.
- [ ] **Concurrency**: a distributed per-conversation lock, so two parallel requests can't overwrite one session (P7·02).
- [ ] **Knowledge**: ground answers with Qdrant RAG (Phase 3) instead of an in-memory order table.
- [ ] **Resilience**: Polly retries and a circuit breaker per model (P6·07). Also cache safe, repeatable answers (P6·09).
- [ ] **Quality gate**: run the eval harness (P6·11) in CI on every prompt or model change.
- [ ] **Packaging**: containers + Compose/Kubernetes, with readiness probes on `/health/ready` (P7·03), or deploy as a Foundry hosted agent (P7·04).
- [ ] **Long-running work**: move refunds and approvals into durable orchestrations with human-in-the-loop (P8·02).
- [ ] **Safety**: a managed content-safety service (for example, Azure AI Content Safety) on top of the regex guards.
- [ ] **Data**: a retention policy (Redis TTL on sessions), GDPR delete (`DELETE /api/conversations/{id}`), and an audit log in durable storage.
- [ ] **Abuse**: global gateway limits (APIM/YARP) in front of the per-tenant limiter, plus alerts on cost spikes.
