# MAF Starter Chat

## Step 1: Architecture

Microsoft Agent Framework (MAF) is Microsoft's framework for building AI agents and graph-based workflows. It brings ideas from Semantic Kernel (SK) and AutoGen together. This starter is deliberately one agent, not a workflow: `ChatService` owns one conversation, the agent applies its instructions and manages the run, and the chat client talks to OpenRouter. In SK, you might configure a `Kernel`, `ChatCompletionAgent`, and a thread or `ChatHistory`; here no SK package or `Kernel` is needed.

```text
Console input -> ChatService -> AIAgent.RunAsync(message, session)
                                      |          |
                                      |      AgentSession / local history
                                      v
                                IChatClient -> OpenAI SDK
                                      -> OpenRouter Chat Completions -> model
Console output <- ChatService <- AgentResponse <- provider response
```

This is a conceptual data flow, not an exact call stack. The session is created before the loop and passed into each run; it is not called after the agent. On a run, the agent consults its history provider, combines relevant history with the new input and agent instructions, calls the client, stores new messages after a successful run, and returns an `AgentResponse`. OpenRouter routes the model request to a provider. The SDK creates the HTTP request and authenticates it with the key.

## Step 2: Project and packages

The project targets .NET 10. The two direct package references are:

| Package | Version | Purpose |
| --- | --- | --- |
| `Microsoft.Agents.AI.OpenAI` | 1.28.0 | Official stable MAF OpenAI integration; brings in the MAF agent implementation, Microsoft.Extensions.AI OpenAI adapter, and OpenAI .NET SDK dependencies. |
| `Microsoft.Extensions.Hosting` | 10.0.0 | Provides the Microsoft configuration components used for JSON, environment variables, and user secrets. This small app constructs its objects directly rather than needing a DI container. |

The installed dependency graph resolves `Microsoft.Agents.AI` 1.28.0, `Microsoft.Extensions.AI.OpenAI` 10.11.0, and `OpenAI` 2.14.0. The project is pinned to a stable MAF version; it does not use a preview package or Semantic Kernel. Check newer stable releases before upgrading. Some individual MAF features may have separate stability annotations.

## Step 3: Configure OpenRouter

Create an OpenRouter account and API key, ensure the model is available to your account, and check its pricing and credit requirements. In a VS Code PowerShell terminal, from the workspace root:

```powershell
$env:OPENROUTER_API_KEY = Read-Host 'OpenRouter API key'
```

This sets the key only for that terminal and its child processes. The input is visible while typed; avoid shared screens and terminals. Alternatively, configure .NET user secrets from the workspace root:

```powershell
dotnet user-secrets set OPENROUTER_API_KEY (Read-Host 'OpenRouter API key') --project .\MafStarterChat\MafStarterChat.csproj
```

The entered value can be visible in the process command line while that command runs. User secrets are outside the repository but are **not encrypted**. Never commit keys or put them in `appsettings.json`. Environment variables take precedence over user secrets, which take precedence over JSON. A configured endpoint receives your API key and prompts, so use only a trusted HTTPS endpoint.

Change `AI:Model` and `AI:Endpoint` in `appsettings.json`, or override them with `AI__Model` and `AI__Endpoint` environment variables. The default is `openai/gpt-4o-mini`, with endpoint `https://openrouter.ai/api/v1`. The SDK uses the Chat Completions API, not the Responses API. OpenRouter and its upstream providers may retain or process submitted data according to their policies; usage can incur costs.

## Step 4: Configuration/AISettings.cs

`AISettings.FromConfiguration` reads the endpoint, model, and key and checks that the endpoint is an absolute HTTPS URL without embedded credentials, query, or fragment, and that model and key are present. It does not validate account access or prove the endpoint operator is trustworthy. It holds the credential in memory but never prints it. This is application configuration, not a MAF abstraction; it plays the same role as settings you would pass to an SK connector.

## Step 5: Agents/ChatAgentFactory.cs

The factory constructs `OpenAIClient` using `ApiKeyCredential` and the configured endpoint, obtains its model-specific Chat Completions client, then calls `AsIChatClient()`. `IChatClient` is the provider-neutral `Microsoft.Extensions.AI` model-inference contract. Its OpenAI adapter translates generic messages and options to the SDK's requests and responses. In SK, the comparable role is a chat-completion service/connector, not the whole `Kernel`.

`chatClient.AsAIAgent(...)` creates a `ChatClientAgent` behind the `AIAgent` return type and supplies the agent name and instructions. `AIAgent` is MAF's common abstraction for creating sessions and running agents; implementations need not all be chat-client based. `ChatClientAgent` is the implementation that builds agent behavior on an `IChatClient`, comparable to SK's `ChatCompletionAgent`. The agent adds instruction, session, and context handling above the client, which only handles inference. The instruction is not a guarantee that a model will obey it.

## Step 6: Services/ChatService.cs

`ChatService` receives an agent and a session and passes both the new text and the same session to `RunAsync`. It returns `AgentResponse.Text`; the response can contain multiple messages or other content, so a richer application may inspect `AgentResponse.Messages` too. This starter does not register tools or implement streaming.

`AgentSession` is an agent-created state container, not simply a message list. Its state can hold local history, provider-specific state, or identifiers for service-managed history depending on the agent and provider. With this Chat Completions setup the history provider stores conversation messages locally in the session and includes prior messages on later calls. The session lives only in this process and is lost on exit; it is not long-term memory or a guarantee of correct recall. Longer conversations increase token use and can exceed the model's context limit. For persistence or bounded history, configure an appropriate history provider and session storage.

During `RunAsync`, the agent's context/history providers prepare input from the session and current turn; the client makes a model call; successful new request and response messages are stored and the result is returned. Tool-enabled agents can perform additional model/tool iterations, but this starter does not configure tools. A failed request may not have been recorded as a successful turn; retry intentionally and do not assume the provider never received it.

## Step 7: Program.cs

The configuration builder loads JSON from the output directory, user secrets, then environment variables. `Program` validates settings, creates one agent and one session, constructs `ChatService`, and reads sequential turns until `exit` or end-of-input. Empty lines are ignored. Errors are handled without printing arbitrary provider exception bodies, which may contain sensitive information. The app deliberately uses direct construction instead of dependency injection for this small console program. `appsettings.json` contains only non-secret defaults; the project file copies it to the output directory.

## Step 8: Run and experiment

From the workspace root:

```powershell
dotnet restore .\MafStarterChat\MafStarterChat.csproj --source https://api.nuget.org/v3/index.json
dotnet run --project .\MafStarterChat\MafStarterChat.csproj --no-restore
```

Try `Hi, my name is Rishi.` followed by `What is my name?`, then enter `exit`. Answers are generated and can vary. The explicit restore source avoids unrelated private feeds that require authentication; it does not change your global NuGet configuration. To run the deterministic offline session check:

```powershell
dotnet restore .\MafStarterChat.Tests\MafStarterChat.Tests.csproj --source https://api.nuget.org/v3/index.json
dotnet run --project .\MafStarterChat.Tests\MafStarterChat.Tests.csproj --no-restore
```

The check uses a fake `IChatClient` to inspect the messages passed by a real MAF agent and session, and verifies missing-key validation. It does not test OpenRouter, authentication, or the real model.

## Semantic Kernel comparison

| Semantic Kernel | MAF | Important distinction |
| --- | --- | --- |
| `Kernel` | `AIAgent` | Not equivalents: a kernel hosts services and plugins; an agent represents agent execution and can run without a kernel. |
| `ChatCompletionAgent` | `ChatClientAgent` | Both wrap chat inference with agent behavior; MAF uses `IChatClient` and `RunAsync`. |
| `ChatHistory` / agent thread | `AgentSession` | A message history is narrower; the session may also contain provider state or a remote conversation identifier. The closest SK lifecycle concept is an agent thread. |
| `KernelFunction` | Function tool, e.g. `AIFunctionFactory.Create` | Both expose callable functions to a model; MAF can register tools directly on the agent without an SK plugin or kernel. No tools are registered here. |
| SK orchestration | MAF workflows | Both coordinate work, but MAF workflows provide explicit graph-based execution, state and control flow; patterns and APIs do not map one-to-one. |

## References

- [MAF overview](https://learn.microsoft.com/en-us/agent-framework/overview/)
- [MAF OpenAI provider](https://learn.microsoft.com/en-us/agent-framework/integrations/by-component/model-providers/openai)
- [Session](https://learn.microsoft.com/en-us/agent-framework/concepts/agents/conversations/session) and [history storage](https://learn.microsoft.com/en-us/agent-framework/concepts/agents/conversations/storage)
- [SK migration guide](https://learn.microsoft.com/en-us/agent-framework/migration-guide/from-semantic-kernel/)
- [NuGet: Microsoft.Agents.AI.OpenAI 1.28.0](https://www.nuget.org/packages/Microsoft.Agents.AI.OpenAI/1.28.0)
- [OpenRouter API reference](https://openrouter.ai/docs/api/reference/overview)