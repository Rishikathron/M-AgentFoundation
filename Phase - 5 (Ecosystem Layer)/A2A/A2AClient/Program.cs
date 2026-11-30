// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 5 · A2A CLIENT — discover and call a remote agent                      ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    KernelFunction / MCP client = call tools. A2A calls another agent.         ║
// ║                                                                              ║
// ║  WHAT CHANGES WITH A2A                                                        ║
// ║    1. Resolve the remote Agent Card from /.well-known/agent-card.json.       ║
// ║    2. Use the card to create a remote AIAgent; sessions carry contextIds.    ║
// ║    3. Or use the raw A2A SDK (no MAF dependency) for framework interop.      ║
// ║    4. A remote AIAgent can also be exposed as an AIFunction to a local agent.║
// ║                                                                              ║
// ║  Run A2AServer in another terminal. Discovery is offline; agent calls are    ║
// ║  opt-in with --live because they consume the configured model quota.         ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using A2A;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 5 · A2A client");

var serverUri = new Uri("http://127.0.0.1:5210");
using var httpClient = new HttpClient { BaseAddress = serverUri };
var resolver = new A2ACardResolver(serverUri, httpClient);
AgentCard card = await resolver.GetAgentCardAsync();

Ui.Info($"Discovered: {card.Name} v{card.Version}");
Ui.Info(card.Description);
foreach (AgentInterface endpoint in card.SupportedInterfaces)
    Ui.Info($"Binding: {endpoint.ProtocolBinding} → {endpoint.Url}");
foreach (A2A.AgentSkill skill in card.Skills)
    Ui.Info($"Skill: {skill.Name} — {skill.Description}");

if (args.Contains("--verify", StringComparer.OrdinalIgnoreCase))
{
    AIAgent verifyAgent = await resolver.GetAIAgentAsync(httpClient);
    AgentResponse verifyResponse = await verifyAgent.RunAsync("Reply with a short protocol test.");
    Ui.Agent("remote MAF agent", verifyResponse.Text);
    await RawProtocolAsync();
    return;
}

if (!args.Contains("--live", StringComparer.OrdinalIgnoreCase))
{
    Ui.Warn("Discovery is verified. Start the server and pass --live to send messages (uses model quota).");
    return;
}

await Ui.RunDemosAsync(
    ("Demo 1: Remote agent session (two turns)", SessionAsync),
    ("Demo 2: Remote AIAgent as a local agent tool", RemoteAsToolAsync),
    ("Demo 3: Raw A2A SDK client (cross-framework interop)", RawProtocolAsync));

async Task SessionAsync()
{
    AIAgent remoteAgent = await resolver.GetAIAgentAsync(httpClient);
    AgentSession session = await remoteAgent.CreateSessionAsync();

    AgentResponse first = await remoteAgent.RunAsync("I need help with my Contoso device.", session);
    Ui.Agent(remoteAgent.Name ?? "remote", first.Text);
    AgentResponse second = await remoteAgent.RunAsync("It is a Model X and the screen stays black.", session);
    Ui.Agent(remoteAgent.Name ?? "remote", second.Text);

    Ui.Info("Streaming a fresh remote task:");
    await foreach (AgentResponseUpdate update in remoteAgent.RunStreamingAsync(
        "Give one safe first troubleshooting step."))
        Console.Write(update.Text);
    Console.WriteLine();
}

async Task RemoteAsToolAsync()
{
    AIAgent remoteAgent = await resolver.GetAIAgentAsync(httpClient);
    AIFunction remoteSupportTool = remoteAgent.AsAIFunction();
    AIAgent coordinator = AIClients.CreateChatClient().AsAIAgent(
        name: "LocalCoordinator",
        instructions: "Use the remote support agent for device issues. Summarize its reply in one sentence.",
        tools: [remoteSupportTool]);

    const string question = "My Contoso Model X screen is black. What should I try first?";
    Ui.User(question);
    AgentResponse response = await coordinator.RunAsync(question);
    Ui.ToolTrace(response.Messages);
    Ui.Agent(coordinator.Name!, response.Text);
}

async Task RawProtocolAsync()
{
    // This is a protocol-level client: it can call an A2A agent implemented in
    // Python, Java, or another .NET framework, not just a MAF AIAgent.
    IA2AClient rawClient = A2AClientFactory.Create(
        card,
        httpClient,
        new A2AClientOptions { PreferredBindings = [ProtocolBindingNames.JsonRpc] });

    SendMessageResponse response = await rawClient.SendMessageAsync(
        "What can this support agent help with?",
        Role.User,
        Guid.NewGuid().ToString("N"));

    if (response.Message is { } message)
    {
        string text = string.Join("", message.Parts.Select(part => part.Text));
        Ui.Agent("raw A2A response", text);
    }
    else if (response.Task is { } task)
    {
        Ui.Info($"Raw A2A returned task {task.Id}, state={task.Status.State}");
        if (task.Status.Message is { } statusMessage)
            Ui.Agent("raw A2A task", string.Join("", statusMessage.Parts.Select(part => part.Text)));
    }
    else
    {
        throw new InvalidOperationException($"Unexpected A2A payload: {response.PayloadCase}");
    }
}
