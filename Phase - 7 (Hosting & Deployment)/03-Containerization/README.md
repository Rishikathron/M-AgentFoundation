# Phase 7 · 03 — Containerization & Deployment

> Part of the MAF learning path. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

**Package status:** the MAF hosting integration is `Microsoft.Agents.AI.Hosting` `1.28.0-preview.261106.1`. It is preview; pin the version and revalidate on upgrades.

In P7·01 you hosted an agent in ASP.NET Core. In P7·02 you made it stateless by keeping sessions in Redis.
This lesson packs that agent into a **Docker image** and runs **2 replicas behind a load balancer**, the same layout
you would use in Azure Container Apps or Kubernetes.

## What this lesson teaches

| Level | File | Concept |
|---|---|---|
| 1 | `Program.cs` | 12-factor config: everything comes from env vars (`AI__ApiKey`, `AI__Model`, `Redis__ConnectionString`). With no key it uses a fake model, so the stack runs offline |
| 2 | `Program.cs` | Liveness vs readiness: `/health/live` means the process is up; `/health/ready` means Redis is reachable |
| 3 | `Program.cs` | JSON console logs (they go to stdout and are collected by the platform), plus graceful shutdown (30 s) |
| 4 | `Dockerfile` | Multi-stage build (SDK, then runtime only); a cached restore layer; non-root `USER $APP_UID`; `HEALTHCHECK` using `--healthcheck` (the image has no curl) |
| 5 | `docker-compose.yml` | Redis + 2 agent replicas + nginx; CPU/memory limits; `depends_on: service_healthy` |
| 6 | `nginx.conf` | Round-robin load balancing. No sticky sessions are needed because state lives in Redis |
| 7 | `verify.ps1` | An end-to-end check: build, start, send 4 turns through the LB (served by different containers), check health and logs, then tear down |

## Endpoints

| Method | Path | Purpose |
|---|---|---|
| GET | `/` | Service info: instance (container id) and model |
| POST | `/chat` | `{ "sessionId": "...", "message": "..." }`. The reply includes the `X-Instance` header |
| GET | `/health/live` | Liveness probe |
| GET | `/health/ready` | Readiness probe (checks Redis) |

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework\Phase - 7 (Hosting & Deployment)\03-Containerization"

# Full automated check (needs Docker Desktop running)
powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1

# Or by hand
docker compose up -d --build --wait
curl http://localhost:8090/
docker compose up -d --scale agent=4      # scale out
docker compose logs agent --tail 5
docker compose down -v
```

Expected `verify.ps1` output (abridged):

```
[c78b0acf1a95] You said "Hi, my name is Asha.". I can see 0 earlier message(s)...
[d1ad768550f3] You said "I ordered a kettle.". I can see 1 earlier message(s)...
-> served by 2 different container(s); history kept because sessions are in Redis
OK: Container stack verified
```

### Using a real model

Create a `.env` file next to `docker-compose.yml`. It is git-ignored and excluded by `.dockerignore`, so it never ends up in the image:

```
AI_API_KEY=sk-or-...
AI_MODEL=openai/gpt-4o-mini
```

## Production notes

- **Secrets never go in the image.** Use env vars from a secret store (Key Vault, K8s Secrets, or Container Apps secrets), or better, use managed identity.
- **Probes map directly to the platform:**
  - K8s `livenessProbe` → `/health/live`, `readinessProbe` → `/health/ready`.
  - Azure Container Apps has the same liveness/readiness probes.
- **Scale on concurrent requests**, not CPU. LLM calls are I/O-bound (KEDA HTTP scaler / ACA HTTP scale rule).
- **Graceful shutdown:** `stop_grace_period` / `terminationGracePeriodSeconds` should be at least `HostOptions.ShutdownTimeout`, so in-flight LLM calls can finish.
- **Stateless replicas + an external session store** (Redis, Cosmos DB) means any replica can serve any turn. Sticky sessions are a smell.
- **Deploying to Azure:**
  - `az containerapp up --source .` builds this same Dockerfile.
  - `azd init` + `azd up` adds infrastructure as code (Bicep).
- **Image hygiene:** pin base image digests in CI, scan images (Trivy / Defender), and use a read-only root filesystem where possible.

Next: [04-FoundryHostedAgents](../04-FoundryHostedAgents/README.md) shows the managed alternative, where Microsoft Foundry runs the container for you.
