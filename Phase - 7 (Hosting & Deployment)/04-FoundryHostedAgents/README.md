# Phase 7 · 04 — Microsoft Foundry Hosted Agents

> Part of the MAF learning path. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

In P7·01–03 **you** host the agent: ASP.NET Core, Redis sessions, Docker, a load balancer and scaling.
With **Foundry Hosted Agents** you ship the *same agent code* as a container, and Microsoft Foundry runs it for you.
Foundry provides the endpoint, an Entra ID identity per agent, per-session VM-isolated sandboxes, scale to zero,
persistent session storage and telemetry.

The contract between your container and Foundry is a small HTTP protocol, so this lesson runs it **locally with no Azure**.
That's the same thing `azd ai agent run` does before `azd deploy`.

```csharp
builder.Services.AddFoundryResponses(agent, sessionStore);   // Microsoft.Agents.AI.Foundry.Hosting
app.MapFoundryResponses();                                   // POST /responses, GET /readiness, ...
```

## What this lesson teaches

| Demo | Concept |
|---|---|
| 1. Raw contract | `POST /responses` (OpenAI Responses shape) and `GET /readiness`; the `id` and `agent_session_id` in the reply |
| 2. Call it like a model | Any OpenAI SDK works as a client. A MAF `ChatClientAgent` on top threads `previous_response_id` for you |
| 3. Streaming | `"stream": true` returns standard Responses SSE events (`response.created` → `output_text.delta` → `response.completed`) |
| 4. Tools in the container | Your tools run server-side. The client only sees `function_call` / `function_call_output` / `message` items |
| 5. Sandbox restart | Scale to zero wipes memory, but `$HOME` persists. `FileSystemAgentSessionStore` + an `AIContextProvider` that keeps the user profile in `session.StateBag` survive the restart |
| 6. Three environments | Fake → OpenRouter → Foundry by config only (`FOUNDRY_PROJECT_ENDPOINT` → `AIProjectClient` + `DefaultAzureCredential`) |

### Two ids, two jobs

| Field | Meaning |
|---|---|
| `previous_response_id` (or `conversation`) | **Which conversation**: selects the history and the `AgentSession` that gets loaded |
| `agent_session_id` | **Which sandbox**: routes the request to the same VM and `$HOME` volume |

## Self-hosted vs Foundry Hosted — which to choose?

| | Self-hosted (P7·01–03) | Foundry Hosted Agents |
|---|---|---|
| You manage | Web server, container, LB, scaling, session store, auth | Only your agent code and container image |
| Endpoint and auth | You build it (API keys, JWT) | Dedicated endpoint, Entra ID, agent identity |
| Scaling | Replicas, HPA/KEDA, sticky-free design | Per-session sandboxes, scale to zero |
| Sessions | Redis / Cosmos (P7·02) | `$HOME` + `/files` persistence, platform conversations |
| Protocols | Anything | Responses, Invocations (custom JSON / webhooks), WebSocket, Activity (Teams/M365) |
| Models | Any provider | Foundry model catalog via the agent identity |
| Best for | Multi-cloud, full control, non-Azure | Azure-first teams that want managed ops |

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 7 (Hosting & Deployment)\04-FoundryHostedAgents"            # offline demos
dotnet run --project "Phase - 7 (Hosting & Deployment)\04-FoundryHostedAgents" -- --live  # real model (OpenRouter)
dotnet run --project "Phase - 7 (Hosting & Deployment)\04-FoundryHostedAgents" -- --serve # http://localhost:8088, then use requests.http
```

## Deploying to Foundry (needs an Azure subscription)

1. Create a Foundry project and deploy a model (for example `gpt-4.1`). You need the **Foundry Project Manager** role.
2. Install and sign in:

   ```bash
   azd ext install azure.ai.agents
   azd auth login
   ```

3. Start from the official .NET template (it contains `azure.yaml` with the `dotnet_10` runtime):

   ```bash
   azd ai agent init --src . --template <Hosted-ChatClientAgent azure.yaml URL from the docs> --project-id "<foundry-project-resource-id>"
   azd env set AZURE_AI_MODEL_DEPLOYMENT_NAME "gpt-4.1"
   ```

4. Copy this lesson's `AgentFactory` and `FoundryHost` code in, then test locally:

   ```bash
   azd ai agent run
   azd ai agent invoke --local "Hello!"
   ```

5. Deploy with `azd deploy`. Foundry injects `FOUNDRY_PROJECT_ENDPOINT`, `AZURE_AI_MODEL_DEPLOYMENT_NAME` and `APPLICATIONINSIGHTS_CONNECTION_STRING`. No API keys are needed.

Docs: [Hosted agents concepts](https://learn.microsoft.com/azure/foundry/agents/concepts/hosted-agents) ·
[Host MAF agents as Foundry hosted agents](https://learn.microsoft.com/azure/foundry/how-to/develop/framework-hosted-agents)

## Production notes

- **Start with the Responses protocol.** Add **Invocations** (`Azure.AI.AgentServer.Invocations`) for webhooks or non-chat JSON.
- In Foundry, use `FoundryAgentSessionStore` (managed) or `FileSystemAgentSessionStore.CreateDefault()` (`$HOME`) instead of `InMemoryAgentSessionStore`.
- `FoundryResponsesOptions.ResilientBackground = true` recovers in-flight background responses after a crash (see Phase 8).
- Shared tools: `AddFoundryToolboxes(credential, "toolbox-name")` exposes a Foundry Toolbox (MCP) to the agent.
- Package status: `Microsoft.Agents.AI.Foundry.Hosting` is **preview**. Pin versions and re-test on upgrade (protocol version 2.0.0).
