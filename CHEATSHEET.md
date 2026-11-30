# 📘 Microsoft Agent Framework — Quick Reference Cheat Sheet

> The **key classes, methods and packages** used across this repo, topic by topic, in the same format as the SK cheat sheet.
> Glance at a topic to recall _what to use_ and _where it comes from_. Rows marked ➕ are useful extras that aren't demoed in a lesson.

**Packages** (versions pinned in each `.csproj`):
- `Microsoft.Agents.AI` / `Microsoft.Agents.AI.OpenAI`: agents
- `Microsoft.Agents.AI.Workflows`: workflows and orchestrations
- `Microsoft.Extensions.AI`: `IChatClient`, `AIFunction`, middleware
- `Microsoft.Extensions.AI.Evaluation.*`: evaluation
- `ModelContextProtocol`: MCP
- `Microsoft.Agents.AI.A2A` / `Microsoft.Agents.AI.Hosting.A2A.AspNetCore`: A2A agents and ASP.NET Core endpoints
- `Microsoft.Agents.AI.Workflows.Declarative`: YAML/Power Fx workflow runtime
- `OpenTelemetry.Exporter.Console`: telemetry
- `Qdrant.Client` / `OllamaSharp`: persistent retrieval and local embeddings (Phase 3)
- `Microsoft.Agents.AI.Hosting` (+ `.OpenAI`, `.A2A.AspNetCore`): ASP.NET Core hosting, `AIHostAgent`, session stores
- `Microsoft.Agents.AI.DevUI`: browser debugging UI
- `Microsoft.Agents.AI.Foundry.Hosting`: Foundry hosted-agent container contract
- `Microsoft.Agents.AI.DurableTask` + `Microsoft.DurableTask.*.AzureManaged`: durable agents on the Durable Task Scheduler
- `Polly.Core`, `System.Threading.RateLimiting`, `Microsoft.Extensions.Caching.StackExchangeRedis`, `StackExchange.Redis`: production plumbing

---

## 📑 Table of Contents

| # | Topic | Folder |
|---|-------|--------|
| 1 | [First agent](#1--first-agent) | `Phase - 1/01-FirstAgent` |
| 2 | [Sessions](#2--sessions) | `Phase - 1/02-AgentSessions` |
| 3 | [Streaming](#3--streaming) | `Phase - 1/03-Streaming` |
| 4 | [Function tools](#4--function-tools) | `Phase - 1/04-FunctionTools` |
| 5 | [Structured output](#5--structured-output) | `Phase - 1/05-StructuredOutput` |
| 6 | [Middleware](#6--middleware) | `Phase - 2/01-Middleware` |
| 7 | [Dependency injection](#7--dependency-injection) | `Phase - 2/02-DependencyInjection` |
| 8 | [Chat history management](#8--chat-history-management) | `Phase - 2/03-ChatHistoryManagement` |
| 9 | [Memory / context providers](#9--memory--context-providers) | `Phase - 2/04-MemoryContextProviders` |
| 10 | [Human in the loop](#10--human-in-the-loop) | `Phase - 2/05-HumanInTheLoop` |
| 11 | [RAG](#11--rag) | `Phase - 3/01-RAG-VectorSearch`, `02-AgenticRAG` |
| 12 | [Workflows](#12--workflows) | `Phase - 4/01-WorkflowBasics` |
| 13 | [Agent orchestrations](#13--agent-orchestrations) | `Phase - 4/02..04` |
| 14 | [Checkpoints + human input in workflows](#14--checkpoints--human-input-in-workflows) | `Phase - 4/05-WorkflowCheckpointHITL` |
| 15 | [MCP](#15--mcp) | `Phase - 5/MCP` |
| 16 | [Observability](#16--observability) | `Phase - 6/01-Observability` |
| 17 | [Guardrails](#17--guardrails) | `Phase - 6/02-GuardRails` |
| 18 | [Evaluation](#18--evaluation) | `Phase - 6/03..04` |
| 19 | [Gotchas](#19--gotchas) | — |
| 20 | [Advanced workflows](#20--advanced-workflows) | `Phase - 4/06..10` |
| 21 | [A2A](#21--a2a-agent-to-agent) | `Phase - 5/A2A` |
| 22 | [Security, extensibility, multimodal](#22--security-extensibility-multimodal) | `Phase - 2/06..08` |
| 23 | [Debugging and DevUI](#23--debugging-and-devui) | `Phase - 6/05-DevUI-Debugging` |
| 24 | [Testing with fake models](#24--testing-with-fake-models) | `Phase - 6/06-Testing-MockLLMs` |
| 25 | [Reliability, rate limits, cost, caching, gateway](#25--reliability-rate-limits-cost-caching-gateway) | `Phase - 6/07..10` |
| 26 | [Evaluation harness](#26--evaluation-harness) | `Phase - 6/11-EvaluationHarness` |
| 27 | [Hosting in ASP.NET Core](#27--hosting-in-aspnet-core) | `Phase - 7/01..03` |
| 28 | [Foundry hosted agents](#28--foundry-hosted-agents) | `Phase - 7/04-FoundryHostedAgents` |
| 29 | [Crash recovery and durable agents](#29--crash-recovery-and-durable-agents) | `Phase - 8/01..02` |
| 30 | [Production composition (capstone)](#30--production-composition-capstone) | `Phase - 8/03-ProductionCaseStudy` |

---

## 1 — First agent

| What | Code | Package | Notes |
|------|------|---------|-------|
| OpenAI-compatible client | `new OpenAIClient(new ApiKeyCredential(key), new OpenAIClientOptions { Endpoint = uri })` | `OpenAI` | Works with OpenRouter, Azure OpenAI, local servers |
| → `IChatClient` | `openAi.GetChatClient(model).AsIChatClient()` | `Microsoft.Extensions.AI.OpenAI` | Provider-neutral abstraction |
| Create agent | `chatClient.AsAIAgent(name:, instructions:, description:, tools:)` | `Microsoft.Agents.AI` | Returns a `ChatClientAgent` (SK: `ChatCompletionAgent`) |
| Full options | `chatClient.AsAIAgent(new ChatClientAgentOptions { Name, ChatOptions = new() { Instructions, Temperature } })` | `Microsoft.Agents.AI` | Model settings go in `ChatOptions` |
| Run | `AgentResponse r = await agent.RunAsync("prompt")` | `Microsoft.Agents.AI` | `r.Text`, `r.Messages`, `r.Usage`, `r.FinishReason` |
| Per-run override | `agent.RunAsync(p, options: new ChatClientAgentRunOptions(new ChatOptions { ... }))` | `Microsoft.Agents.AI` | Merges over agent defaults |

## 2 — Sessions

| What | Code | Package | Notes |
|------|------|---------|-------|
| New conversation | `AgentSession s = await agent.CreateSessionAsync()` | `Microsoft.Agents.AI` | SK: `ChatHistory` / `AgentThread` |
| Continue | `agent.RunAsync("next", s)` | | The session keeps the history |
| Persist | `JsonElement j = await agent.SerializeSessionAsync(s)` | | Store it in a file, Redis, SQL, … |
| Restore | `await agent.DeserializeSessionAsync(j)` | | Same conversation, new object |

## 3 — Streaming

| What | Code | Package | Notes |
|------|------|---------|-------|
| Stream | `await foreach (AgentResponseUpdate u in agent.RunStreamingAsync(p, s))` | `Microsoft.Agents.AI` | `u.Text` is the chunk |
| Merge chunks | `updates.ToAgentResponse()` | | Full response + usage afterwards |

## 4 — Function tools

| What | Code | Package | Notes |
|------|------|---------|-------|
| Tool from method | `AIFunctionFactory.Create(MyClass.Method)` | `Microsoft.Extensions.AI` | SK: `[KernelFunction]` |
| Describe | `[Description("...")]` on the method and parameters | `System.ComponentModel` | Becomes the JSON schema the model sees |
| Explicit name | `AIFunctionFactory.Create(fn, name: "get_time")` | | **Required for local functions** (otherwise you get compiler names like `<Main>g__X_0`) |
| Give to agent | `AsAIAgent(..., tools: [t1, t2])` | | Invoked automatically |
| ➕ Tool mode | `new ChatOptions { ToolMode = ChatToolMode.RequireAny / None }` | | SK: `FunctionChoiceBehavior` (extra, not demoed) |

## 5 — Structured output

| What | Code | Package | Notes |
|------|------|---------|-------|
| Typed result | `AgentResponse<T> r = await agent.RunAsync<T>(prompt)` → `r.Result` | `Microsoft.Agents.AI` | JSON schema built from `T` |
| Shape hints | `[Description]` on record properties | | Improves extraction quality |

## 6 — Middleware

| What | Code | Package | Notes |
|------|------|---------|-------|
| Agent-run middleware | `agent.AsBuilder().Use(runFunc: (msgs, session, opts, inner, ct) => ..., runStreamingFunc: null).Build()` | `Microsoft.Agents.AI` | SK: prompt/agent filters |
| Short-circuit | `return new AgentResponse(new ChatMessage(ChatRole.Assistant, "blocked"))` | | Don't call `inner` |
| Function middleware | `.Use((AIAgent a, FunctionInvocationContext ctx, next, ct) => ...)` | `Microsoft.Agents.AI` | SK: `IFunctionInvocationFilter`; `ctx.Function`, `ctx.Arguments` |
| Chat-client middleware | `chatClient.AsBuilder().Use(getResponseFunc: (msgs, opts, inner, ct) => ..., null).Build()` | `Microsoft.Extensions.AI` | Sees the raw model request |
| Order | the **first** `.Use` is the **outermost** layer | | Same as ASP.NET Core |

## 7 — Dependency injection

| What | Code | Package | Notes |
|------|------|---------|-------|
| Share a model client | `services.AddSingleton<IChatClient>(_ => ...)` | `Microsoft.Extensions.DependencyInjection` | SK: `AddKernel()` |
| Named agents | `services.AddKeyedSingleton<AIAgent>("support", (sp, _) => sp.GetRequiredService<IChatClient>().AsAIAgent(...))` | | Resolve with `GetRequiredKeyedService<AIAgent>("support")` |
| Tools with deps | a tool class registered in DI; its methods are turned into tools with `AIFunctionFactory.Create(instance.Method)` | | Constructor-injected repositories |

## 8 — Chat history management

| What | Code | Package | Notes |
|------|------|---------|-------|
| History provider | `new InMemoryChatHistoryProvider(new InMemoryChatHistoryProviderOptions { ChatReducer = r, ReducerTriggerEvent = ...BeforeMessagesRetrieval })` | `Microsoft.Agents.AI` | Plug into `ChatClientAgentOptions` |
| Keep last N | `new MessageCountingChatReducer(targetCount)` | `Microsoft.Extensions.AI` | SK: `ChatHistoryTruncationReducer` |
| Summarize old | `new SummarizingChatReducer(chatClient, targetCount, threshold)` | `Microsoft.Extensions.AI` | SK: `ChatHistorySummarizationReducer` |
| Inspect | `provider.GetMessages(session)` / `SetMessages(...)` | | |

## 9 — Memory / context providers

| What | Code | Package | Notes |
|------|------|---------|-------|
| Custom memory | `class M : AIContextProvider` | `Microsoft.Agents.AI` | SK: memory plugins |
| Before each run | `override ProvideAIContextAsync(InvokingContext ctx, ct) => new AIContext { Instructions = "...", Messages, Tools }` | | Inject facts, tools or instructions |
| After each run | `override StoreAIContextAsync(InvokedContext ctx, ct)` | | `ctx.RequestMessages`: learn from the user |

## 10 — Human in the loop

| What | Code | Package | Notes |
|------|------|---------|-------|
| Needs approval | `new ApprovalRequiredAIFunction(tool)` | `Microsoft.Extensions.AI` | Run stops instead of calling the tool |
| Find requests | `response.Messages.SelectMany(m => m.Contents).OfType<ToolApprovalRequestContent>()` | | `(FunctionCallContent)req.ToolCall` shows the name and arguments |
| Answer | `agent.RunAsync(new ChatMessage(ChatRole.User, [req.CreateResponse(approved, reason)]), session)` | | Same session |

## 11 — RAG

| What | Code | Package | Notes |
|------|------|---------|-------|
| Embeddings | `IEmbeddingGenerator<string, Embedding<float>>`: `GenerateAsync(texts)`, `GenerateVectorAsync(text)` | `Microsoft.Extensions.AI`, `OllamaSharp` | Phase 3 uses local `all-minilm:l6-v2` embeddings, 384 dimensions |
| Persistent ingestion | `QdrantKnowledgeStore.EnsureCollectionAsync()` / `UpsertAsync(documents)` | `Qdrant.Client` | Model-specific collections, stable point ids, schema validation; no automatic collection deletion |
| Database retrieval | `QdrantKnowledgeStore.SearchAsync(query, source, top, cancellationToken)` | `Qdrant.Client` | Server-side cosine ranking and indexed source filter; no hand-written cosine loop |
| Auto RAG | `new TextSearchProvider(searchFunc, new TextSearchProviderOptions { SearchTime = BeforeAIInvoke, CitationsPrompt, ContextPrompt })` | `Microsoft.Agents.AI` | Results are injected before every call |
| Agentic RAG | `SearchTime = OnDemandFunctionCalling`, `FunctionToolName`, `FunctionToolDescription` | | The model decides when to search |
| Result | `new TextSearchProvider.TextSearchResult { Text, SourceName, SourceLink }` | | Enables citations |

## 12 — Workflows

| What | Code | Package | Notes |
|------|------|---------|-------|
| Class executor | `class X() : Executor<TIn, TOut>("id") { override ValueTask<TOut> HandleAsync(TIn m, IWorkflowContext ctx, CancellationToken ct) }` | `Microsoft.Agents.AI.Workflows` | One step in the graph |
| Lambda executor | `Func<TIn,TOut> f = ...; f.BindAsExecutor("id")` | | Quick steps |
| Output | `[YieldsOutput(typeof(string))]` + `ctx.YieldOutputAsync(x)` | | **The attribute is required** |
| Build | `new WorkflowBuilder(start).AddEdge(a, b).WithOutputFrom(b).Build()` | | |
| Branch | `.AddSwitch(src, sw => sw.AddCase<T>(t => cond, [exec]).WithDefault([exec]))` | | Conditional routing |
| Parallel | `.AddFanOutEdge(src, [a, b])`, `.AddFanInBarrierEdge([a, b], join)` | | `join` gets each message separately |
| Run | `Run run = await InProcessExecution.RunAsync(wf, input)` → `run.NewEvents` | | `NewEvents` can be enumerated **once** |
| Stream | `await using StreamingRun r = await InProcessExecution.RunStreamingAsync(wf, input)`; `r.WatchStreamAsync()` | | `WorkflowOutputEvent`, `ExecutorInvokedEvent`, `SuperStepCompletedEvent`, `WorkflowErrorEvent` |
| Shared state | `ctx.QueueStateUpdateAsync(k, v, scopeName: "shared")`, `ctx.ReadStateAsync<T>(k, scopeName: "shared")` | | Applied at the end of the super-step |
| Custom events | `class MyEvent(object d) : WorkflowEvent(d)`; `ctx.AddEventAsync(new MyEvent(..))` | | Progress / telemetry |
| Diagram | `WorkflowVisualizer.ToMermaidString(wf)` | | Paste into mermaid.live |

## 13 — Agent orchestrations

| What | Code | Package | Notes |
|------|------|---------|-------|
| Sequential | `AgentWorkflowBuilder.BuildSequential(a, b, c)` | `Microsoft.Agents.AI.Workflows` | Each agent sees previous output |
| Concurrent | `AgentWorkflowBuilder.BuildConcurrent([a, b])` | | Fan-out + aggregate |
| Handoff | `AgentWorkflowBuilder.CreateHandoffBuilderWith(triage).WithHandoffs(triage, [x, y]).WithHandoffs([x, y], triage).Build()` | | The model calls `handoff_to_N` tools |
| Group chat | `AgentWorkflowBuilder.CreateGroupChatBuilderWith(ag => new RoundRobinGroupChatManager(ag) { MaximumIterationCount = 2 }).AddParticipants(a, b).Build()` | | SK: `AgentGroupChat` |
| Run agent workflow | `RunStreamingAsync(wf, new List<ChatMessage>{...})` then `run.TrySendMessageAsync(new TurnToken(emitEvents: true))` | | `AgentResponseUpdateEvent` streams tokens |
| Agent as tool | `AIFunction t = worker.AsAIFunction()` | `Microsoft.Agents.AI` | Manager / worker hierarchy |
| ➕ Workflow as agent | `workflow.AsAIAgent(...)` | | Nest workflows inside agents |

## 14 — Checkpoints + human input in workflows

| What | Code | Package | Notes |
|------|------|---------|-------|
| Ask a human | `RequestPort.Create<TReq, TResp>("approval")`, used as an edge target | `Microsoft.Agents.AI.Workflows` | Emits `RequestInfoEvent` |
| Answer | `evt.Request.TryGetDataAs(out TReq q)` → `run.SendResponseAsync(evt.Request.CreateResponse(answer))` | | |
| Checkpoints | `CheckpointManager.CreateInMemory()` / `CheckpointManager.CreateJson(new FileSystemJsonCheckpointStore(dir))` | | Pass to `RunStreamingAsync(wf, in, mgr)` |
| Resume | `InProcessExecution.ResumeStreamingAsync(wf, run.LastCheckpoint, mgr)` | | Pending requests are re-emitted |

## 15 — MCP

| What | Code | Package | Notes |
|------|------|---------|-------|
| Server | `services.AddMcpServer().WithStdioServerTransport().WithTools<T>()` | `ModelContextProtocol` | Log to **stderr** only |
| Server tools | `[McpServerToolType] class`, `[McpServerTool, Description] static method` | | Names become `snake_case` |
| Client | `await McpClient.CreateAsync(new StdioClientTransport(new() { Command, Arguments }))` | | `HttpClientTransport` for remote servers |
| Discover | `IList<McpClientTool> tools = await client.ListToolsAsync()` | | |
| Use in agent | `AsAIAgent(tools: [.. tools])` | | `McpClientTool` **is** an `AIFunction` |

## 16 — Observability

| What | Code | Package | Notes |
|------|------|---------|-------|
| Agent spans | `agent.AsBuilder().UseOpenTelemetry("src", c => c.EnableSensitiveData = true)` | `Microsoft.Agents.AI` | `invoke_agent`, `execute_tool` |
| Model spans + metrics | `chatClient.AsBuilder().UseOpenTelemetry(sourceName: "src")` | `Microsoft.Extensions.AI` | `chat` spans, `gen_ai.client.token.usage` |
| Export | `Sdk.CreateTracerProviderBuilder().AddSource("src").AddConsoleExporter()` | `OpenTelemetry.Exporter.Console` | Swap for OTLP → Aspire Dashboard / App Insights |
| Sensitive data | `EnableSensitiveData = true` | | **Dev only**: records prompts and answers |

## 17 — Guardrails

| What | Code | Notes |
|------|------|-------|
| Input guard | agent-run middleware that returns a refusal `AgentResponse` | Injection and off-topic checks, with no model call |
| PII redaction | agent-run middleware that rewrites user messages before `inner.RunAsync` | Regex here; Presidio / Content Safety in production |
| Output guard | middleware that inspects `response.Text` after `inner.RunAsync` | Redact or block |
| Tool guard | function middleware that returns an error string instead of calling `next` | The model receives the refusal as the tool result |

## 18 — Evaluation

| What | Code | Package | Notes |
|------|------|---------|-------|
| Judge model | `new ChatConfiguration(judgeChatClient)` | `Microsoft.Extensions.AI.Evaluation` | Use a strong model in production |
| Quality evaluators | `RelevanceEvaluator`, `CoherenceEvaluator`, `FluencyEvaluator`, `CompletenessEvaluator`, `GroundednessEvaluator` | `...Evaluation.Quality` | Score 1–5 + reason |
| Extra context | `additionalContext: [new GroundednessEvaluatorContext(sourceText)]` | | Required by some evaluators |
| Agent evaluators | `ToolCallAccuracyEvaluator` (+ `ToolCallAccuracyEvaluatorContext(tools)`), `TaskAdherenceEvaluator`, `IntentResolutionEvaluator` | `...Evaluation.Quality` | `AIEVAL001` preview diagnostic |
| Evaluate | `EvaluationResult r = await ev.EvaluateAsync(messages, chatResponse, chatConfig, additionalContext)` | | `r.Get<NumericMetric>(name)` |
| Verdict | `metric.Interpretation.Rating` / `.Failed` | | Use in CI asserts |
| NLP (offline) | `BLEUEvaluator` + `BLEUEvaluatorContext(refs)`, `F1Evaluator` + `F1EvaluatorContext(ref)`, `GLEUEvaluator` | `...Evaluation.NLP` | No model call; good for regression tests |
| Custom | `class X : IEvaluator { EvaluationMetricNames; EvaluateAsync(...) }` returning `BooleanMetric` / `NumericMetric` | `...Evaluation` | Business rules |
| Store + cache | `DiskBasedReportingConfiguration.Create(path, evaluators, chatConfig, enableResponseCaching: true, executionName:)` | `...Evaluation.Reporting` | Judge answers are cached |
| Scenario | `await using ScenarioRun run = await cfg.CreateScenarioRunAsync("name"); await run.EvaluateAsync(...)` | | Result is written on dispose |
| HTML report | `new HtmlReportWriter(path).WriteReportAsync(results)` | | CLI alternative: `dotnet aieval report` |

## 19 — Gotchas

| Problem | Fix |
|---|---|
| Tool appears as `_Main_g_GetWeather_0_3` | Pass `name:` to `AIFunctionFactory.Create` or use class methods |
| Empty response, `finishReason: length` | Reasoning model ran out of tokens, so remove or raise `MaxOutputTokens` (`.ConfigureOptions(o => o.MaxOutputTokens = null)`) |
| "Cannot output object of type String. Expecting one of []" | Add `[YieldsOutput(typeof(string))]` to the executor |
| Workflow events printed only once | `Run.NewEvents` is single-enumeration, so call `.ToList()` |
| Shared state not visible | Use `scopeName: "shared"`; updates apply after the super-step |
| MCP server breaks the protocol | Something wrote to stdout; send logs to stderr |
| `HTTP 429 free-models-per-day` | Daily free quota is used up; cached lessons still run |
| Preview diagnostics (`MEAI001`, `MAAI001`, `MAAIW001`, `OPENAI001`, `AIEVAL001`) | Suppressed once in `Directory.Build.props` |

## 20 — Advanced workflows

| What | Code | Notes |
|---|---|---|
| Conditional edge | `.AddEdge<T>(from, to, predicate, label: "approved")` | Every matching edge runs; use `AddSwitch` for first-match semantics |
| Multi-target route | `.AddFanOutEdge<T>(from, targets, (message, _) => targetIndexes, label: "...")` | Selector returns indexes into the targets list |
| Loop | `.AddEdge(a, b).AddEdge(b, a)` | A cycle is a back-edge; every round advances the workflow |
| Halt guard | `await context.RequestHaltAsync()` | Use with explicit maximum iterations |
| Per-run state | `ReadOrInitStateAsync<T>(key, factory)` + `QueueStateUpdateAsync(key, value)` | State updates apply after the super-step |
| Typed executor state | `StatefulExecutor<TState,TInput>` + `StatefulExecutorOptions` | Use workflow state instead of instance fields for request data |
| Fresh executor per run | `ExecutorBindingExtensions.BindExecutor((id, config) => ValueTask.FromResult(new MyExecutor(id)), "id")` | Factory binding avoids shared-instance field leakage |
| Build YAML | `DeclarativeWorkflowBuilder.Build<TInput>(yamlPath, new DeclarativeWorkflowOptions(agentProvider))` | YAML actions use Power Fx (`=...`) |
| Host local agents from YAML | Implement `ResponseAgentProvider` | Map declarative agent names to local agents; persist sessions in production |
| Visualize | `WorkflowVisualizer.ToMermaidString(workflow)` / `ToDotString(workflow)` | Graphs can be reviewed and versioned |

## 21 — A2A (agent-to-agent)

| What | Code | Package | Notes |
|---|---|---|---|
| Server registration | `builder.Services.AddA2AServer(agent)` | `Microsoft.Agents.AI.Hosting.A2A` | Registers task/session backing services |
| JSON-RPC endpoint | `app.MapA2AJsonRpc(agent, "/a2a")` | `.Hosting.A2A.AspNetCore` | Expose the remote agent endpoint |
| HTTP+JSON endpoint | `app.MapA2AHttpJson(agent, "/a2a/http")` | `.Hosting.A2A.AspNetCore` | Alternate protocol binding |
| Agent Card | `AgentCard` + `AgentInterface` + `AgentSkill` | `A2A` | Advertise skills, bindings, modalities and capabilities at `/.well-known/agent-card.json` |
| Discovery | `new A2ACardResolver(baseUri, httpClient).GetAgentCardAsync()` | `A2A` | Resolve endpoint metadata before connecting |
| Remote MAF agent | `await resolver.GetAIAgentAsync(httpClient)` | `Microsoft.Agents.AI.A2A` | Use normal `RunAsync`, sessions and streaming |
| Remote agent tool | `remoteAgent.AsAIFunction()` | `Microsoft.Agents.AI` | Agent-to-agent call nested as an agent tool |
| Framework-neutral client | `A2AClientFactory.Create(card, httpClient, options)` | `A2A` | Raw SDK interoperates with any implementation of the protocol |
| Trust boundary | Authenticate, authorize, isolate tenant/task/session IDs | ASP.NET Core | Wire `contextId`/`taskId` are not credentials; never trust them as identity |

## 22 — Security, extensibility, multimodal

| What | Code | Notes |
|---|---|---|
| Who is calling | `AsyncLocal` request context (`RequestContext.RunAsUserAsync(user, ...)`) or `ClaimsPrincipal` | Tools read the tenant from the **server**, never from model arguments |
| Least privilege | Build the agent per request with only the tools the role allows | A tool the model never sees can't be misused |
| Authorization at call time | Function middleware: `agent.AsBuilder().Use((agent, ctx, next, ct) => ...)` | Re-check permission and audit every call (defense in depth) |
| Indirect prompt injection | Spotlight untrusted tool output (`<<untrusted>> … <</untrusted>>`) + taint tracking | Block high-risk tools after untrusted content is read |
| Custom chat-client middleware | `class X(IChatClient inner) : DelegatingChatClient(inner)` + `builder.Use(inner => new X(inner))` | Logging, metering, fallback, caching |
| Dynamic context / tools | `class P : AIContextProvider` → override `ProvideAIContextAsync` | Add instructions, messages or tools per run |
| Wrap an agent | `class V(AIAgent inner) : DelegatingAIAgent(inner)` → override `RunCoreAsync` | Validation, retry, re-ask |
| Agent from scratch | `class A : AIAgent` → `CreateSessionCoreAsync`, `RunCoreAsync`, `RunCoreStreamingAsync` | Non-LLM agents in the same workflows |
| Images, audio, documents | `new ChatMessage(ChatRole.User, [new TextContent(...), new DataContent(bytes, "image/png")])` | `UriContent(uri, mediaType)` lets the provider download |

## 23 — Debugging and DevUI

| What | Code | Notes |
|---|---|---|
| See the exact prompt | `DelegatingChatClient` **under** the agent that prints `messages` + `options.Tools` | Instructions and tools are what the model really gets |
| Inspect a conversation | `await agent.SerializeSessionAsync(session)` | The history that is re-sent each turn (= tokens = cost) |
| Real tool exceptions | Function middleware with try/catch around `next(ctx, ct)` | The model only sees "Error: Function failed." |
| Workflow timeline | Watch `ExecutorInvokedEvent` / `ExecutorCompletedEvent` / `AgentResponseUpdateEvent` | Plus `WorkflowVisualizer.ToMermaidString(workflow)` |
| DevUI | `builder.AddAIAgent(...)`; `AddOpenAIResponses()`; `AddOpenAIConversations()`; `AddDevUI()` → `MapOpenAIResponses()`; `MapOpenAIConversations()`; `MapDevUI()` | **Development only**: no auth |

## 24 — Testing with fake models

| Level | Technique |
|---|---|
| Tools | Plain unit tests; inject `TimeProvider` → `FakeTimeProvider` |
| Agent | Scripted `IChatClient` (`ScriptedChatClient`): assert on **what was sent** (instructions, tools, user text) |
| Tool loop | Script `CallTool(...)` then `Reply(...)` |
| Failures | Fake that throws 503/429 or delays → assert timeout/retry/fallback |
| HTTP API | `builder.WebHost.UseTestServer()` + `app.GetTestClient()` |
| Live smoke | `[Trait("Category","Live")]`, skipped unless `MAF_LIVE_TESTS=1`; assert behaviour, not exact text |

## 25 — Reliability, rate limits, cost, caching, gateway

| What | Code | Notes |
|---|---|---|
| Retry + timeout + breaker | `new ResiliencePipelineBuilder().AddTimeout(...).AddRetry(...).AddCircuitBreaker(...).AddTimeout(...).Build()` | Outer timeout = whole call; inner timeout = each attempt |
| Fallback model | `DelegatingChatClient` that catches and calls the backup | Record which model answered (`response.ModelId`) |
| Requests per user | `PartitionedRateLimiter.Create(... RateLimitPartition.GetTokenBucketLimiter(user, ...))` | ASP.NET Core: `AddRateLimiter` + `RequireRateLimiting` + `Retry-After` |
| Tokens per minute / in-flight | `TokenBucketRateLimiter`, `ConcurrencyLimiter` | Acquire `estimatedTokens` permits |
| Cost | `response.Usage.InputTokenCount / OutputTokenCount` × price per 1M | Ledger per tenant/user/model; budgets → refuse (HTTP 402) |
| Response cache | `chatClient.AsBuilder().UseDistributedCache(IDistributedCache)` | Redis = `AddStackExchangeRedisCache`; never cache tool-using or personal answers blindly |
| Semantic cache | Embed the prompt → nearest neighbour above a threshold | Higher hit rate, risk of wrong answers; scope by tenant |
| Gateway | An OpenAI-compatible proxy: aliases, virtual keys, cache, limits, fallback | Agents just set `OpenAIClientOptions.Endpoint` |

## 26 — Evaluation harness

| What | Code | Notes |
|---|---|---|
| Dataset | `dataset.jsonl`: input, reference, expected tools, tags | Version it with the prompt |
| Custom evaluator | `class E : IEvaluator` → `EvaluateAsync(messages, response, chatConfiguration, additionalContext, ct)` | Pass case data with `class C(...) : EvaluationContext(...)` |
| Reference metric | `new F1Evaluator().EvaluateAsync(response, additionalContext: [new F1EvaluatorContext(reference)])` | Read with `result.Get<NumericMetric>(F1Evaluator.F1MetricName)` |
| LLM-as-judge | `new RelevanceEvaluator().EvaluateAsync(..., new ChatConfiguration(judgeClient))` | Use a stronger model as the judge |
| Gate in CI | Baseline JSON vs candidate → regressed cases → `--ci` exit code 1 | Fails the build when quality drops |

## 27 — Hosting in ASP.NET Core

| What | Code | Package | Notes |
|---|---|---|---|
| Register agent by name | `builder.AddAIAgent("support", instructions)` or `AddAIAgent("x", (sp, name) => ...)` | `Microsoft.Agents.AI.Hosting` | Keyed singleton: `sp.GetRequiredKeyedService<AIAgent>("support")` |
| OpenAI-compatible endpoints | `builder.AddOpenAIResponses()` / `AddOpenAIChatCompletions()` → `app.MapOpenAIResponses(agent)` / `MapOpenAIChatCompletions(agent)` | `.Hosting.OpenAI` | Any OpenAI SDK can call your agent |
| Session store | `class S : AgentSessionStore` (Get / Save / Delete) — `InMemoryAgentSessionStore` for dev | `.Hosting` | Use Redis/DB when there is more than 1 instance |
| Load → run → save | `var host = new AIHostAgent(agent, store, "support"); var s = await host.GetOrCreateSessionAsync(key); … await host.SaveSessionAsync(key, s)` | `.Hosting` | Stateless servers; any instance can continue |
| Tenant partition | `new AgentSessionStoreKey(conversationId, null).WithPartition("tenant", tenantId)` | `.Hosting` | Another tenant's id can't load the session |
| Concurrency | Per-conversation distributed lock (Redis `SET NX PX`) | — | Prevents lost updates on parallel turns |
| Health + containers | `AddHealthChecks()` → `/health/live` + `/health/ready`; Dockerfile + compose + nginx | ASP.NET Core | Readiness checks dependencies (Redis) |

## 28 — Foundry hosted agents

| What | Code | Notes |
|---|---|---|
| Container contract | `builder.Services.AddFoundryResponses(agent, sessionStore)` → `app.MapFoundryResponses()` | `POST /responses` + `GET /readiness` (port 8088) |
| Call it | Any OpenAI Responses client; `previous_response_id` threads the conversation | Streaming = standard Responses SSE |
| State | `FileSystemAgentSessionStore` under `$HOME` | Survives sandbox restart / scale to zero |
| Real model in Foundry | `new AIProjectClient(new Uri(endpoint), new DefaultAzureCredential()).AsAIAgent(options)` | Switch by config (`FOUNDRY_PROJECT_ENDPOINT`) |

## 29 — Crash recovery and durable agents

| What | Code | Notes |
|---|---|---|
| Checkpoint store on disk | `CheckpointManager.CreateJson(new FileSystemJsonCheckpointStore(dir))` | Taken after every super-step |
| Run with a session id | `InProcessExecution.RunStreamingAsync(workflow, input, manager, sessionId)` | |
| "Where was I?" | `await manager.GetLatestCheckpointAsync(sessionId)` → `ResumeStreamingAsync(workflow, checkpoint, manager)` | Works in a new process |
| At-least-once | Idempotency key per side effect (charge, e-mail) | A step can run twice after a crash |
| Durable agents | `services.ConfigureDurableAgents(o => o.AddAIAgent(agent, timeToLive), workerBuilder: w => { w.UseDurableTaskScheduler(cs); w.AddTasks(...); }, clientBuilder: c => c.UseDurableTaskScheduler(cs))` | `Microsoft.Agents.AI.DurableTask` |
| Durable session | `host.Services.GetDurableAgentProxy("Concierge")` | History lives in the scheduler; serialize only the session id |
| Agent in orchestration | `DurableAIAgent a = context.GetAgent("Writer")` | Replay-safe; fan-out with `Task.WhenAll` |
| Human approval | `context.WaitForExternalEvent<T>("Approval", timeout)` ↔ `client.RaiseEventAsync(id, "Approval", data)` | Waits days with no thread held |
| Retries | `context.CallActivityAsync<T>("Publish", input, TaskOptions.FromRetryPolicy(new RetryPolicy(maxNumberOfAttempts: 4, firstRetryInterval: TimeSpan.FromMilliseconds(500), backoffCoefficient: 2)))` | Exponential backoff |
| Start / watch | `client.ScheduleNewOrchestrationInstanceAsync(name, input, new StartOrchestrationOptions(id))`, `WaitForInstanceCompletionAsync` | Dashboard: http://localhost:8082 (emulator) |

## 30 — Production composition (capstone)

| Layer (outside → in) | Where |
|---|---|
| Exception handler (problem+json) → authentication → per-tenant rate limiter | ASP.NET Core pipeline |
| `AIHostAgent` + Redis `AgentSessionStore` (tenant partition) | Endpoint |
| Agent middleware: input guard → output guard; function middleware: permission + audit | `agent.AsBuilder().Use(...)` |
| Chat-client pipeline: OpenTelemetry → usage meter (budget, cost) → fallback (primary → backup) | `chatClient.AsBuilder().Use(...)` |
