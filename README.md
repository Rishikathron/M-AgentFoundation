# 🤖 Microsoft Agent Framework (MAF) — Learning Path for Semantic Kernel Developers

> You already know **Semantic Kernel**. This repo teaches **Microsoft Agent Framework** topic by topic. There is **one small, runnable console project per topic**, grouped into phases like the SK workspace.
> Every lesson starts with a boxed header: **what you know from SK → what changes in MAF → the demos**.

- 📘 API quick reference: [CHEATSHEET.md](./CHEATSHEET.md)
- 🧠 Companion conceptual curriculum: [Agent Intelligence & System Design](./Agent%20Intelligence%20%26%20System%20Design/README.md)
- 🧩 Open everything at once: `MafLearning.slnx` (VS 2022 17.13+ / VS Code C# Dev Kit / `dotnet build MafLearning.slnx`)

---

## 🗺 Roadmap

| Phase | # | Project | Topic | SK equivalent |
|---|---|---|---|---|
| **1 · Core Agents** | 01 | [FirstAgent](./Phase%20-%201%20(Core%20Agents)/01-FirstAgent) | `IChatClient` → `AIAgent`, `RunAsync`, options, usage | `Kernel` + `ChatCompletionAgent` |
| | 02 | [AgentSessions](./Phase%20-%201%20(Core%20Agents)/02-AgentSessions) | Multi-turn `AgentSession`, serialize / restore | `ChatHistory`, `AgentThread` |
| | 03 | [Streaming](./Phase%20-%201%20(Core%20Agents)/03-Streaming) | `RunStreamingAsync`, merging updates | `GetStreamingChatMessageContentsAsync` |
| | 04 | [FunctionTools](./Phase%20-%201%20(Core%20Agents)/04-FunctionTools) | `AIFunctionFactory`, tool choice | `[KernelFunction]` plugins |
| | 05 | [StructuredOutput](./Phase%20-%201%20(Core%20Agents)/05-StructuredOutput) | `RunAsync<T>` typed results | `ResponseFormat = typeof(T)` |
| **2 · Engineering Layer** | 01 | [Middleware](./Phase%20-%202%20(Engineering%20Layer)/01-Middleware) | Agent-run, function and chat-client middleware | Filters |
| | 02 | [DependencyInjection](./Phase%20-%202%20(Engineering%20Layer)/02-DependencyInjection) | Agents + tools from DI, keyed agents | `AddKernel`, DI plugins |
| | 03 | [ChatHistoryManagement](./Phase%20-%202%20(Engineering%20Layer)/03-ChatHistoryManagement) | Chat-history providers, reducers (truncate / summarize) | `ChatHistoryReducer`, token budgeting |
| | 04 | [MemoryContextProviders](./Phase%20-%202%20(Engineering%20Layer)/04-MemoryContextProviders) | `AIContextProvider`; regex baseline + opt-in structured LLM extraction | Memory / `IMemoryStore` |
| | 05 | [HumanInTheLoop](./Phase%20-%202%20(Engineering%20Layer)/05-HumanInTheLoop) | `ApprovalRequiredAIFunction` tool approvals | Auto-function-invocation filter |
| | 06 | [SecurityAndTenantIsolation](./Phase%20-%202%20(Engineering%20Layer)/06-SecurityAndTenantIsolation) | Authentication → user context, least-privilege tools per role, function-level authorization + audit, tenant-partitioned sessions, indirect prompt injection *(offline)* | Function filters + your own auth |
| | 07 | [CustomExtensibility](./Phase%20-%202%20(Engineering%20Layer)/07-CustomExtensibility) | Custom `DelegatingChatClient`, `AIContextProvider`, `DelegatingAIAgent`, an `AIAgent` from scratch *(offline)* | Custom `IChatCompletionService`, filters |
| | 08 | [MultimodalAgents](./Phase%20-%202%20(Engineering%20Layer)/08-MultimodalAgents) | `DataContent` / `UriContent` images and documents, modality routing, extract → reason, real vision model | `ImageContent`, `BinaryContent` |
| **3 · Knowledge Layer** | 01 | [RAG-VectorSearch](./Phase%20-%203%20(Knowledge%20Layer)/01-RAG-VectorSearch) | Ollama embeddings → persistent Qdrant → `TextSearchProvider` with citations | `TextSearchProvider`, vector stores |
| | 02 | [AgenticRAG](./Phase%20-%203%20(Knowledge%20Layer)/02-AgenticRAG) | Agent chooses async Qdrant search tools with source filters | Search plugin + auto function calling |
| **4 · Workflows & Multi-Agent** | 01 | [WorkflowBasics](./Phase%20-%204%20(Workflows%20&%20Multi-Agent)/01-WorkflowBasics) | Executors, edges, switch, fan-out/in, shared state, events *(offline)* | Process framework |
| | 02 | [SequentialConcurrent](./Phase%20-%204%20(Workflows%20&%20Multi-Agent)/02-SequentialConcurrent) | Sequential pipeline, concurrent fan-out | `SequentialOrchestration`, `ConcurrentOrchestration` |
| | 03 | [HandoffAndGroupChat](./Phase%20-%204%20(Workflows%20&%20Multi-Agent)/03-HandoffAndGroupChat) | Triage → specialist handoff, round-robin group chat | `HandoffOrchestration`, `AgentGroupChat` |
| | 04 | [AgentAsTool](./Phase%20-%204%20(Workflows%20&%20Multi-Agent)/04-AgentAsTool) | `agent.AsAIFunction()` manager / worker | Agent as plugin |
| | 05 | [WorkflowCheckpointHITL](./Phase%20-%204%20(Workflows%20&%20Multi-Agent)/05-WorkflowCheckpointHITL) | `RequestPort` human input, checkpoints, durable resume *(offline)* | Process state / external events |
| | 06 | [ConditionalRouting](./Phase%20-%204%20(Workflows%20&%20Multi-Agent)/06-ConditionalRouting) | Labelled conditional edges, multi-target routing, confidence-gated classification | Process event routing |
| | 07 | [WorkflowLoops](./Phase%20-%204%20(Workflows%20&%20Multi-Agent)/07-WorkflowLoops) | Cycles, per-run counters, halt guards, reflection loop | Process cycles, `AgentGroupChat` termination |
| | 08 | [SharedState](./Phase%20-%204%20(Workflows%20&%20Multi-Agent)/08-SharedState) | Scope visibility, `StatefulExecutor`, run isolation, factory bindings *(offline)* | Process step state |
| | 09 | [DeclarativeWorkflows](./Phase%20-%204%20(Workflows%20&%20Multi-Agent)/09-DeclarativeWorkflows) | Foundry-style YAML, Power Fx, loops, local `ResponseAgentProvider` *(offline core)* | Process definitions |
| | 10 | [DynamicAgentSelection](./Phase%20-%204%20(Workflows%20&%20Multi-Agent)/10-DynamicAgentSelection) | Agent registry, confidence policy, allow-listed dispatch *(offline core)* | Custom orchestration manager |
| **5 · Ecosystem Layer** | — | [MCP/McpServer](./Phase%20-%205%20(Ecosystem%20Layer)/MCP/McpServer) | Expose tools as an MCP server (stdio) | MCP server w/ SK plugins |
| | — | [MCP/McpClient](./Phase%20-%205%20(Ecosystem%20Layer)/MCP/McpClient) | Use MCP tools from a MAF agent | `AsKernelFunction()` |
| | — | [A2A/A2AServer](./Phase%20-%205%20(Ecosystem%20Layer)/A2A/A2AServer) | ASP.NET Core A2A server, Agent Card, JSON-RPC + HTTP+JSON | Remote agent endpoint |
| | — | [A2A/A2AClient](./Phase%20-%205%20(Ecosystem%20Layer)/A2A/A2AClient) | Discovery, remote sessions, streaming, agent-as-tool, raw protocol client | Cross-framework agent calls |
| **6 · Operational Layer** | 01 | [Observability](./Phase%20-%206%20(Operational%20Layer)/01-Observability) | OpenTelemetry traces + GenAI metrics | SK OTel switches |
| | 02 | [GuardRails](./Phase%20-%206%20(Operational%20Layer)/02-GuardRails) | Prompt-injection, topic, PII and tool guards | Prompt / function filters |
| | 03 | [Evaluation-Quality](./Phase%20-%206%20(Operational%20Layer)/03-Evaluation-Quality) | LLM-as-judge (Relevance, Groundedness), disk reporting, HTML report | — (new) |
| | 04 | [Evaluation-AgentBehavior](./Phase%20-%206%20(Operational%20Layer)/04-Evaluation-AgentBehavior) | BLEU / F1 golden sets, custom `IEvaluator`, ToolCallAccuracy | — (new) |
| | 05 | [DevUI-Debugging](./Phase%20-%206%20(Operational%20Layer)/05-DevUI-Debugging) | Prompt and conversation inspection, failing-tool diagnosis, workflow trace + Mermaid graph, **MAF DevUI** | — (new) |
| | 06 | [Testing-MockLLMs](./Phase%20-%206%20(Operational%20Layer)/06-Testing-MockLLMs) | xUnit levels 1–7: tools → fake model → tool loop → guardrails → failures → HTTP API → live smoke (`dotnet test`) | Mocking `IChatCompletionService` |
| | 07 | [Reliability](./Phase%20-%206%20(Operational%20Layer)/07-Reliability) | Timeout, retry, Polly retry, circuit breaker, model fallback, full resilience pipeline *(offline)* | `HttpClient` resilience |
| | 08 | [RateLimiting-CostTracking](./Phase%20-%206%20(Operational%20Layer)/08-RateLimiting-CostTracking) | Token usage → cost, cost ledger, RPM / TPM / concurrency limits, budgets *(offline)* | — (new) |
| | 09 | [Caching](./Phase%20-%206%20(Operational%20Layer)/09-Caching) | Exact-match cache, cache keys, shared **Redis** cache + TTL, safe caching, semantic cache | — (new) |
| | 10 | [LLMGateway](./Phase%20-%206%20(Operational%20Layer)/10-LLMGateway) | OpenAI-compatible gateway: model aliases, virtual keys, Redis cache + rate limits, automatic fallback | — (LiteLLM / APIM style) |
| | 11 | [EvaluationHarness](./Phase%20-%206%20(Operational%20Layer)/11-EvaluationHarness) | Dataset → batch eval → scorecard + quality gates → baseline vs candidate regressions → CI exit code | — (new) |
| **7 · Hosting & Deployment** | 01 | [AspNetCoreHosting](./Phase%20-%207%20(Hosting%20&%20Deployment)/01-AspNetCoreHosting) | Agents in DI by name, REST endpoints, stateless conversations, streaming, OpenAI-compatible endpoints | `AddKernel` in a Web API |
| | 02 | [SessionsAndScaling](./Phase%20-%207%20(Hosting%20&%20Deployment)/02-SessionsAndScaling) | Redis session store across 3 instances, tenant partitions, TTL + delete, distributed lock, instance failure | — |
| | 03 | [Containerization](./Phase%20-%207%20(Hosting%20&%20Deployment)/03-Containerization) | Dockerfile, docker-compose, nginx load balancer, health probes, scale-out | — |
| | 04 | [FoundryHostedAgents](./Phase%20-%207%20(Hosting%20&%20Deployment)/04-FoundryHostedAgents) | Foundry hosted-agent contract (`/responses`), streaming, server-side tools, sandbox restart, fake → OpenRouter → Foundry | Azure AI Agent Service |
| **8 · Advanced Enterprise** | 01 | [CrashRecovery](./Phase%20-%208%20(Advanced%20Enterprise)/01-CrashRecovery) | Resume from checkpoints, idempotency keys, real process crash + supervisor, poison step → dead letter → replay *(offline)* | Process state |
| | 02 | [DurableAgents](./Phase%20-%208%20(Advanced%20Enterprise)/02-DurableAgents) | **Durable Task Scheduler**: durable sessions, chaining, fan-out, human-in-the-loop + retries, worker failover | — (new) |
| | 03 | [ProductionCaseStudy](./Phase%20-%208%20(Advanced%20Enterprise)/03-ProductionCaseStudy) | **Capstone**: multi-tenant support agent with auth, tool permissions, guardrails, Redis sessions, fallback, rate limits, budgets, cost, OTel | — |

**Suggested order:** go top to bottom. Phases 1–2 are the foundation.
- Inside every lesson, the demos go from **easy → production-grade**.
- Lessons marked *(offline)* use scripted fake models (`ScriptedChatClient`), so they always run and cost nothing. Add `--live` where offered to use the real model.

## 🧠 Companion track: agent intelligence and system design

The eight implementation phases teach **how to build with MAF**. The companion [Agent Intelligence & System Design track](./Agent%20Intelligence%20%26%20System%20Design/README.md) teaches **why agent systems behave as they do**: reasoning patterns, planning, tool selection, memory, autonomy, failure analysis, multi-agent coordination, and evaluation. It links every concept to existing code lessons and includes a small experiment in each topic. It does not add another implementation phase.

## 🧪 Reading the examples: deterministic, LLM-driven, production-oriented

Hard-coded behavior is not automatically outdated. The repository deliberately keeps deterministic examples for mechanics that should be repeatable, testable, or safe. Where model judgment is the subject, an LLM-driven mode is provided or identified separately.

| Level | What it demonstrates | Examples |
|---|---|---|
| 1. Deterministic baseline | Clear behavior without provider variability; useful for learning control flow and regression tests | P2·04 default, P4·01 workflow mechanics, P4·07 guessing loop, P4·10 keyword router, P6·11 simulated evaluation, P8·02 default |
| 2. LLM-powered behavior | Model-generated routing, reflection, memory extraction, or responses | P2·04 `--llm-memory`, P4·07 `--live`, P4·10 `--live`, P6·11 `--live`, selected P7 demos, P8·02 `--live` |
| 3. Production-oriented policy | The model proposes or generates; application code validates, authorizes, limits, measures, and records the result | P4·10 allow-listed routing, P2·04 validated/untrusted memory values (with production requirements documented), P6·07 reliability and P8·03 capstone |

This is not a claim that every demo is production-ready. Each lesson README describes whether its fake is an intentional offline stand-in, whether its live mode exercises genuine model behavior, and what remains for production. The offline evaluation model in P6·11 demonstrates the harness—not real-model quality.

### 🎯 AI-engineer topic → lesson

| Topic | Where |
|---|---|
| LLM gateway | P6·10 |
| Caching (exact, Redis, semantic) | P6·09, P6·10 |
| Automatic fallback | P6·07, P6·10, P8·03 |
| Rate limits | P6·08 (in-process), P6·10 + P8·03 (Redis / ASP.NET Core) |
| Cost tracking, token budgets, model selection | P6·08, P8·03 |
| LLM evaluation harness | P6·03, P6·04, **P6·11** |
| Production-ready agents | P7·01–04, **P8·03** |
| Hosting, DI, HTTP APIs, containers, scaling, sessions | P7·01–03, P2·02 |
| Microsoft Foundry hosted agents | P7·04 |
| A2A: protocol, client, server, Agent Cards, cross-framework | P5 A2A |
| MCP | P5 MCP |
| Durable execution: sessions, crash recovery, long-running, distributed, DTS, retries | P4·05, P8·01, P8·02 |
| Conditional routing, loops, shared state, declarative YAML, dynamic selection | P4·06–10 |
| DevUI, workflow visualization, debugging, tracing, conversation inspection | P6·05, P6·01 |
| Security: authentication, authorization, tenant isolation | P2·06, P8·03 |
| Prompt injection (direct + indirect), tool security | P6·02, P2·06, P8·03 |
| Multimodal agents | P2·08 |
| Custom extensibility | P2·07 |
| Testing with mock LLMs | P6·06 |
| Reliability: timeouts, retries, fallbacks, circuit breakers | P6·07 |

---

## 🔁 SK → MAF in one table

| Semantic Kernel | Microsoft Agent Framework |
|---|---|
| `Kernel` + `IChatCompletionService` | `IChatClient` (Microsoft.Extensions.AI) → `chatClient.AsAIAgent(...)` |
| `ChatCompletionAgent` | `ChatClientAgent` (what `AsAIAgent` returns) |
| `ChatHistory` / `AgentThread` | `AgentSession` (`CreateSessionAsync`, `Serialize/DeserializeSessionAsync`) |
| `[KernelFunction]` plugin | any method → `AIFunctionFactory.Create(method)` |
| `FunctionChoiceBehavior.Auto()` | automatic (tools are invoked by default); `ChatOptions.ToolMode` |
| Filters (`IFunctionInvocationFilter`, …) | Middleware: `agent.AsBuilder().Use(...)`, `chatClient.AsBuilder().Use(...)` |
| `ChatHistoryReducer` | `InMemoryChatHistoryProvider` + `IChatReducer` |
| Memory / `TextSearchProvider` | `AIContextProvider`, `TextSearchProvider` |
| Agent orchestrations / Process framework | `Microsoft.Agents.AI.Workflows` (`WorkflowBuilder`, `AgentWorkflowBuilder`) |
| `OpenAIPromptExecutionSettings.ResponseFormat` | `agent.RunAsync<T>()` |
| OTel experimental switches | `.UseOpenTelemetry()` on agent and chat client |
| (none) | `Microsoft.Extensions.AI.Evaluation.*` |

---

## ▶ How to run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet build MafLearning.slnx
dotnet run --project "Phase - 1 (Core Agents)\01-FirstAgent"
```

For MCP, build the server once and then run the client, which starts the server itself:

```powershell
dotnet build "Phase - 5 (Ecosystem Layer)\MCP\McpServer"
dotnet run --project "Phase - 5 (Ecosystem Layer)\MCP\McpClient"
```

For A2A, start the server in one terminal and verify it from a second terminal without model calls:

```powershell
dotnet run --project "Phase - 5 (Ecosystem Layer)\A2A\A2AServer" -- --offline
dotnet run --project "Phase - 5 (Ecosystem Layer)\A2A\A2AClient" -- --verify
```

Use the server without `--offline` and the client with `--live` to try model-backed remote sessions and tool composition.

For tests (P6·06). Run them from the lesson folder, because its `global.json` opts in to Microsoft.Testing.Platform:

```powershell
cd "Phase - 6 (Operational Layer)\06-Testing-MockLLMs"; dotnet test
```

### 🐳 Local infrastructure (Docker)

Lessons that need a service check for it at startup and print the `docker run` command if it is missing.

```powershell
docker run -d --name maf-redis -p 6379:6379 redis:7-alpine
docker run -d --name qdrant -p 6333:6333 -p 6334:6334 qdrant/qdrant
docker run -d --name maf-dts -p 8080:8080 -p 8082:8082 mcr.microsoft.com/dts/dts-emulator:latest
```

| Service | Used by | What for |
|---|---|---|
| **Qdrant** (+ Ollama embeddings) | P3·01, P3·02 | Vector search / RAG |
| **Redis** | P6·09 Caching | Shared LLM response cache with TTL (`IDistributedCache`) |
| | P6·10 LLMGateway | Gateway cache (per tenant) + requests-per-minute counters |
| | P7·02 SessionsAndScaling | `AgentSessionStore` shared by instances, TTL, per-conversation lock |
| | P7·03 Containerization | Session store in docker-compose |
| | P8·03 ProductionCaseStudy | Sessions per tenant + usage / cost per tenant per month |
| **Durable Task Scheduler** emulator | P8·02 DurableAgents | Durable agent sessions and orchestrations (dashboard: http://localhost:8082) |
| Files on disk | P1·02, P4·05, P8·01, P7·04 | Session JSON, workflow checkpoints |
| **SQLite** | — | Not used. Durable state uses Redis, the DTS, or checkpoint files. In production, use SQL Server or PostgreSQL for audit and cost ledgers. |

### Configuration

- `Shared/MafLearning.Shared` reads **the same settings as `MafStarterChat`**: `MafStarterChat/appsettings.json` → `AI:Endpoint`, `AI:Model` (non-secret defaults only).
- A **live model call** needs an API key, which is never stored in this repo. It comes from MafStarterChat's **user secrets** (shared by the starter chat and every lesson) or the `OPENROUTER_API_KEY` environment variable. Deterministic fake-model lessons can run without a key:

  ```powershell
  dotnet user-secrets set OPENROUTER_API_KEY (Read-Host 'OpenRouter API key') --project .\MafStarterChat\MafStarterChat.csproj
  ```

- Load order (later wins): `appsettings.json` → user secrets → environment variables (e.g. `OPENROUTER_API_KEY`, `AI__Model`).
- Current chat model: `liquid/lfm-3-1.7b:free` on OpenRouter.
- Phase 3 uses [retrievalsettings.json](./Shared/MafLearning.Shared/retrievalsettings.json):
  Qdrant gRPC `http://localhost:6334`, Ollama `http://localhost:11434`, and
  `all-minilm:l6-v2` embeddings (384 dimensions), matching the SK Qdrant lesson.
  Override with `Qdrant__Endpoint` and `RetrievalEmbeddings__Endpoint`,
  `RetrievalEmbeddings__Model`, `RetrievalEmbeddings__Dimensions`.
- Phase 3 creates separate `maf_learning_*` collections, never deletes existing
  SK collections, and performs ranking/filtering in Qdrant. Its embedding calls
  are local, not the OpenRouter embedding helper's `AI:EmbeddingModel`.

### Package version status

Checked against NuGet package version indexes on **2026-11-30**:

| Package family | Version used | Status |
|---|---:|---|
| `Microsoft.Agents.AI.OpenAI`, `Microsoft.Agents.AI.Workflows`, `Microsoft.Agents.AI.Workflows.Declarative` | `1.28.0` | Latest stable listed |
| `Microsoft.Agents.AI.DurableTask` | `1.16.0` | Latest stable listed |
| `Microsoft.Agents.AI.Hosting`, `Microsoft.Agents.AI.DevUI`, `Microsoft.Agents.AI.A2A`, `Microsoft.Agents.AI.Hosting.A2A.AspNetCore`, `Microsoft.Agents.AI.Foundry.Hosting` | `1.28.0-preview.261106.1` | Preview integration packages |
| `Microsoft.Agents.AI.Hosting.OpenAI` | `1.28.0-alpha.261106.1` | Alpha integration package |

The preview/alpha labels are intentional and are called out in the relevant lessons; pin versions and revalidate when upgrading. This checks the listed MAF packages, **not every third-party dependency** in the full dependency graph.

Verify retrieval using real local services without a remote chat-model request:

```powershell
dotnet run --project "Phase - 3 (Knowledge Layer)\01-RAG-VectorSearch" -- --verify-retrieval
dotnet run --project "Phase - 3 (Knowledge Layer)\02-AgenticRAG" -- --verify-retrieval
```

See the two Phase 3 READMEs for startup prerequisites, data lifecycle, and limits.

### 💾 Response cache and free-tier quota

The free OpenRouter tier allows **50 requests/day**. To make lessons re-runnable, every chat client goes through `UseDistributedCache(...)`, backed by a folder cache in `.maf-cache/`:

- The first run of a lesson calls the model. Later runs with identical prompts replay instantly for free.
- `MAF_NO_CACHE=1` forces fresh calls. Deleting `.maf-cache` resets everything.
- If you hit `HTTP 429 … free-models-per-day`, wait for the daily reset or add OpenRouter credits.
- Phase 3 embedding generation and Qdrant queries do not use this response cache.
- This disk cache is a learning convenience. The production version (a shared Redis cache) is taught in P6·09.

### 🧱 Repository layout

```
M-Agent Framework/
├─ Directory.Build.props          net10.0, nullable, shared NoWarn for preview APIs
├─ MafLearning.slnx               all lessons, grouped by phase
├─ CHEATSHEET.md                  API quick reference
├─ Agent Intelligence & System Design/  conceptual track · experiments
├─ Shared/MafLearning.Shared/     clients · disk cache · fake models · Qdrant store · local infra checks · UI
├─ Phase - 1 (Core Agents)/       01..05
├─ Phase - 2 (Engineering Layer)/ 01..08
├─ Phase - 3 (Knowledge Layer)/   01..02
├─ Phase - 4 (Workflows & Multi-Agent)/ 01..10
├─ Phase - 5 (Ecosystem Layer)/MCP/{McpServer,McpClient}
├─ Phase - 5 (Ecosystem Layer)/A2A/{A2AServer,A2AClient}
├─ Phase - 6 (Operational Layer)/ 01..11
├─ Phase - 7 (Hosting & Deployment)/ 01..04
├─ Phase - 8 (Advanced Enterprise)/  01..03   (03 = capstone)
└─ MafStarterChat/                starter chat and chat configuration
```

Each lesson folder has `Program.cs`, which holds the lesson itself (header, numbered demos, comments), and `README.md`, which is the overview plus run instructions.

---

## ⚠ Notes about the small free model

- `lfm-3-1.7b` is a **reasoning** model: it "thinks" before answering, so never give it a tiny `MaxOutputTokens`. The evaluation lessons remove the evaluators' 800-token cap for that reason.
- Being small, it occasionally produces imperfect JSON or routing decisions. The lessons show the defensive patterns (retry, validation). With a GPT-4o-class model everything just gets more reliable — **the code does not change**.

## 🔐 Security

- The OpenRouter key lives in **user secrets** (`%APPDATA%\Microsoft\UserSecrets\MafStarterChat-2d5a5a51-…\secrets.json`), outside the repository. `appsettings.json` holds only the endpoint and model names.
- User secrets are a **development** mechanism: they are not encrypted. Containers and servers get the key from environment variables injected by the platform (see P7·03), and production uses a vault (Azure Key Vault / managed identity).
- A key that was ever committed or shared in plain text must be **revoked and replaced** at <https://openrouter.ai/settings/keys>, then stored with the `dotnet user-secrets set` command above.
