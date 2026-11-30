// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 5 · A2A SERVER — publish an agent over HTTP                            ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    Kernel plugins expose tools to one application; they are not remote agents.║
// ║                                                                              ║
// ║  WHAT CHANGES WITH A2A                                                        ║
// ║    • An Agent Card advertises identity, capabilities, skills and endpoints.  ║
// ║    • A2A JSON-RPC / HTTP+JSON endpoints exchange tasks/messages remotely.    ║
// ║    • MCP is agent → tool/context. A2A is agent ↔ agent.                      ║
// ║                                                                              ║
// ║  LOCAL DEVELOPMENT HOST                                                       ║
// ║    http://127.0.0.1:5210/.well-known/agent-card.json  discovery               ║
// ║    http://127.0.0.1:5210/a2a                              JSON-RPC            ║
// ║    http://127.0.0.1:5210/a2a/http                         HTTP+JSON           ║
// ║    This sample has no authentication and is loopback-only. Do not expose it  ║
// ║    to a network without auth, authorization, tenant isolation and TLS.       ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using A2A;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting.A2A;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.AI;
using System.Runtime.CompilerServices;

var builder = WebApplication.CreateBuilder(args);
bool offline = args.Contains("--offline", StringComparer.OrdinalIgnoreCase);
IChatClient chatClient = offline ? new OfflineChatClient() : AIClients.CreateChatClient();
AIAgent supportAgent = chatClient.AsAIAgent(
    name: "SupportAgent",
    description: "A customer-support agent for product, billing and account questions.",
    instructions: offline
        ? "Reply with a short offline transport-test response."
        : "Help the user with product questions. Do not claim to make account changes or issue refunds. Ask for no passwords or secrets.");

// Registers the A2A host, including its task/session services.
builder.Services.AddA2AServer(supportAgent);

var app = builder.Build();
app.Urls.Add("http://127.0.0.1:5210");

// Both bindings point at the same hosted agent. Clients choose a binding from the card.
app.MapA2AJsonRpc(supportAgent, "/a2a");
app.MapA2AHttpJson(supportAgent, "/a2a/http");

// A public A2A Agent Card endpoint. Keep the advertised URLs consistent with the host.
var card = new AgentCard
{
    Name = "SupportAgent",
    Description = "A customer-support agent for product, billing and account questions.",
    Version = "1.0.0",
    SupportedInterfaces =
    [
        new AgentInterface
        {
            Url = "http://127.0.0.1:5210/a2a",
            ProtocolBinding = ProtocolBindingNames.JsonRpc,
            ProtocolVersion = "1.0",
        },
        new AgentInterface
        {
            Url = "http://127.0.0.1:5210/a2a/http",
            ProtocolBinding = ProtocolBindingNames.HttpJson,
            ProtocolVersion = "1.0",
        },
    ],
    Capabilities = new AgentCapabilities { Streaming = true },
    Skills =
    [
        new A2A.AgentSkill
        {
            Id = "customer-support",
            Name = "Customer support",
            Description = "Answers product questions and explains support next steps.",
            Tags = ["support", "product"],
            Examples = ["How do I reset my device?"],
            InputModes = ["text/plain"],
            OutputModes = ["text/plain"],
        },
    ],
    DefaultInputModes = ["text/plain"],
    DefaultOutputModes = ["text/plain"],
};

app.MapGet("/.well-known/agent-card.json", () => Results.Json(card));

Console.WriteLine("A2A SupportAgent listening on http://127.0.0.1:5210");
Console.WriteLine("Agent Card: http://127.0.0.1:5210/.well-known/agent-card.json");
Console.WriteLine(offline ? "Offline mode: deterministic replies; no model requests." : "Model-backed mode: requests use the MafStarterChat configuration.");
Console.WriteLine("Press Ctrl+C to stop.");
await app.RunAsync();

internal sealed class OfflineChatClient : IChatClient
{
    public ChatClientMetadata Metadata { get; } = new("Offline A2A verification client");

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string prompt = messages.LastOrDefault()?.Text ?? "";
        var response = new ChatMessage(ChatRole.Assistant, $"Offline A2A reply: {prompt}");
        return Task.FromResult(new ChatResponse(response));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ChatResponse response = await GetResponseAsync(messages, options, cancellationToken);
        yield return new ChatResponseUpdate(ChatRole.Assistant, response.Text);
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose()
    {
    }
}
