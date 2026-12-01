# PHASE 7 · 01 — Hosting agents in ASP.NET Core (self-hosted agents)

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

Building an agent and **making it available** to users and other services are different jobs. This lesson turns agents into a web service that you host yourself (App Service, Container Apps, AKS, a VM…).

**Package status:** the OpenAI-compatible hosting endpoints use `Microsoft.Agents.AI.Hosting.OpenAI` `1.28.0-alpha.261106.1`. It is an alpha integration package; pin the version and revalidate endpoint behavior on upgrades.

## What this lesson teaches

| Demo | Concept | Key API |
|---|---|---|
| 1 | Register agents in DI **by name**; resolve them anywhere | `builder.AddAIAgent("support", instructions).WithAITool(...)`, `GetRequiredKeyedService<AIAgent>("support")`, `[FromKeyedServices("support")]` |
| 2 | Your own REST endpoint for any registered agent | `POST /agents/{name}/chat` → 404 for unknown agents |
| 3 | Conversations over HTTP with a **stateless** server | `SerializeSessionAsync` / `DeserializeSessionAsync` per request |
| 4 | Token streaming | `RunStreamingAsync` + `TypedResults.ServerSentEvents` |
| 5 | Standard **OpenAI-compatible** endpoints in one line; a remote MAF agent calling them | `AddOpenAIResponses()`, `MapOpenAIResponses(support)`, `MapOpenAIChatCompletions(support)` |
| 6 | Production basics | API key (401 ProblemDetails), `/health/live` + `/health/ready`, request timeouts, exception handler |

### SK → MAF

| Semantic Kernel | Agent Framework |
|---|---|
| `services.AddKernel()` + plugins, hand-written controllers | `builder.AddAIAgent(name, ...)` registers a keyed `AIAgent`; `MapOpenAIResponses` exposes it |
| One `Kernel` shared by many features | Many named agents, each with its own tools and instructions |
| `ChatHistory` kept in memory per user | `AgentSession` serialized to JSON → any store, any instance |

## Things worth noticing

- `AddAIAgent(name, instructions)` without a client uses the `IChatClient` registered with `AddChatClient(...)`. Changing models or adding a gateway is one line in DI.
- The OpenAI endpoints are mounted at `/{agentName}/v1/...`. Any OpenAI SDK, in any language, can call your agent. Tools run **on the server**.
- When MAF consumes a hosted agent remotely, set `UseProvidedChatClientAsIs = true`. The server already executed the tools; the returned tool calls are informational only.
- Health checks are anonymous on purpose: Kubernetes and Container Apps probe them.

## Production notes

- Replace the demo API key with Entra ID / JWT bearer auth ([Phase 2 · 06](../../Phase%20-%202%20(Engineering%20Layer)/06-SecurityAndTenantIsolation/README.md)), and keep keys in Key Vault.
- Put rate limiting and budgets in front of the agent ([Phase 6 · 08](../../Phase%20-%206%20(Operational%20Layer)/08-RateLimiting-CostTracking/README.md)) or route the model through the [LLM gateway](../../Phase%20-%206%20(Operational%20Layer)/10-LLMGateway/README.md).
- The in-memory session dictionary only works with one instance. [Lesson 02](../02-SessionsAndScaling/README.md) moves it to Redis.
- Add OpenTelemetry ([Phase 6 · 01](../../Phase%20-%206%20(Operational%20Layer)/01-Observability/README.md)) so every HTTP request has a trace including model and tool spans.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 7 (Hosting & Deployment)\01-AspNetCoreHosting"              # demos, fake model, random port
dotnet run --project "Phase - 7 (Hosting & Deployment)\01-AspNetCoreHosting" -- --live    # real model
dotnet run --project "Phase - 7 (Hosting & Deployment)\01-AspNetCoreHosting" -- --serve   # keep running on :5300
```

With `--serve`, use [requests.http](./requests.http) (VS Code REST Client) or curl.

Read [Program.cs](./Program.cs) top to bottom: the server setup comes first, then the client-side demos.
