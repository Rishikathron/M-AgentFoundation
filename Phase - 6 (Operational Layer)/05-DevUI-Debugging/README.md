# Phase 6 · 05 — DevUI & Debugging Agents

> Part of the MAF learning path. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

**Package status:** `Microsoft.Agents.AI.DevUI` is `1.28.0-preview.261106.1`, and its OpenAI Responses hosting integration is `1.28.0-alpha.261106.1`. These are prerelease packages; keep DevUI development-only and revalidate on upgrades.

"Why did the agent say *that*?" To answer it you need to see four things:
- what the model **received**
- what the conversation **stores**
- which **tools** ran, and how they failed
- how a **workflow** executed

Then you want all of it in a **UI**.

## What this lesson teaches

| Demo | Technique | Key API |
|---|---|---|
| 1. Prompt inspection | A `DelegatingChatClient` *under* the agent prints every model request: instructions, tool list, user/assistant/tool messages | `chatClient.AsBuilder().Use(inner => new PromptInspector(inner))` |
| 2. Conversation inspection | The session JSON is the ground truth of what is re-sent each turn (tokens = cost) | `agent.SerializeSessionAsync(session)` |
| 3. Failing tool | The model only sees `"Error: Function failed."`. Function middleware logs the real exception, the args and the duration | `.AsBuilder().Use(FunctionInvocationContext …)` |
| 4. Workflow trace | Timeline from `ExecutorInvokedEvent` / `AgentResponseUpdateEvent` / `ExecutorCompletedEvent`, plus a Mermaid graph | `WorkflowVisualizer.ToMermaidString(workflow)` |
| 5. DevUI | A browser app to chat with agents, run workflows, see the graph and inspect conversations | `AddDevUI()` / `MapDevUI()` |

### DevUI wiring

```csharp
builder.Services.AddChatClient(chatClient);
builder.AddAIAgent("support", "...").WithAITool(AIFunctionFactory.Create(GetOrderStatus));
builder.AddWorkflow("writer-editor", (sp, key) => AgentWorkflowBuilder.BuildSequential(key, [writer, editor]))
       .AddAsAIAgent();

builder.AddOpenAIResponses();        // DevUI chats through the Responses API
builder.AddOpenAIConversations();    // ...and stores chats as Conversations
builder.AddDevUI();

app.MapOpenAIResponses();
app.MapOpenAIConversations();
if (app.Environment.IsDevelopment()) app.MapDevUI();   // never expose in production
```

Endpoints DevUI uses (Demo 5 calls them directly):

| Endpoint | Shows |
|---|---|
| `GET /devui` | The UI |
| `GET /v1/entities` | Every registered agent and workflow |
| `GET /v1/entities/{id}/info` | Agent details, or the workflow graph (`workflow_dump.edge_groups`) |
| `POST /v1/conversations` | Creates a chat |
| `POST /v1/responses` | Sends a message (`metadata.entity_id` selects the agent or workflow) |
| `GET /v1/conversations/{id}/items` | Inspects messages, tool calls and tool outputs |

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 6 (Operational Layer)\05-DevUI-Debugging"              # all demos, offline
dotnet run --project "Phase - 6 (Operational Layer)\05-DevUI-Debugging" -- --serve   # open http://localhost:5400/devui
dotnet run --project "Phase - 6 (Operational Layer)\05-DevUI-Debugging" -- --serve --live
```

In DevUI, pick `support` and ask *"Where is order 1042?"*. Open the tool-call panel, then switch to the `writer-editor` workflow to see the graph.

## Production notes

- DevUI is a **development tool**. Map it only in Development. If you must reach it remotely, set `DevUIOptions.AuthToken` and `AllowRemoteAccess`.
- Prompt and conversation logging can capture **PII**. Log at Debug level, redact, and never enable it by default in production.
- Never put exception details in the tool result the model sees: they can leak hostnames and secrets, and enable prompt-injection pivots. Log them on the server instead (Demo 3).
- For production tracing, use OpenTelemetry (P6·01) and send it to Aspire Dashboard, Jaeger or App Insights. DevUI is for the inner loop.
- Put Mermaid graphs from `WorkflowVisualizer` in PR descriptions or docs so reviewers can see workflow changes.
