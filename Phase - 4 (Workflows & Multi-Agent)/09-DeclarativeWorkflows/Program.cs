// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 4 · 09 — DECLARATIVE WORKFLOWS (YAML + Power Fx)                       ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    KernelProcess / ProcessBuilder: C# defines every step and event route.     ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    DeclarativeWorkflowBuilder.Build<TInput>(yaml, options) converts Foundry  ║
// ║    workflow YAML (Copilot Studio object model) into an executable Workflow.  ║
// ║    Power Fx expressions (=...) evaluate variables and route conditions.     ║
// ║    ResponseAgentProvider is the adapter between InvokeAzureAgent YAML action ║
// ║    and your actual agent runtime. Here it maps YAML names to local MAF agents║
// ║    so the whole sample runs locally, without Azure or Foundry.               ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. YAML only: conditional approval, Foreach, retry loop (offline)          ║
// ║    2. YAML invokes local MAF agents: classifier → deterministic routing       ║
// ║       (model-backed; subject to the configured provider's quota)              ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.Runtime.CompilerServices;
using System.Text;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Agents.AI.Workflows.Declarative;
using Microsoft.Extensions.AI;

Ui.Title("Phase 4 · 09 — Declarative workflows");

IChatClient chatClient = AIClients.CreateChatClient();
AIAgent triageAgent = chatClient.AsAIAgent(
    name: "TriageAgent",
    instructions: "Return ONLY a JSON object with fields category (Billing, Technical, Account or Other) and confidence (number 0..1). Classify the customer message. Use low confidence if unclear.");
AIAgent resolutionAgent = chatClient.AsAIAgent(
    name: "ResolutionAgent",
    instructions: "Answer customer support questions in at most two helpful sentences.");

var provider = new LocalAgentProvider(new Dictionary<string, AIAgent>(StringComparer.Ordinal)
{
    [triageAgent.Name!] = triageAgent,
    [resolutionAgent.Name!] = resolutionAgent,
});
var options = new DeclarativeWorkflowOptions(provider);

await Ui.RunDemosAsync(
    ("Demo 1: YAML business process (offline)", RunOrderWorkflowAsync),
    (args.Contains("--live", StringComparer.OrdinalIgnoreCase)
        ? ("Demo 2: YAML orchestrates local MAF agents", RunSupportWorkflowAsync)
        : ("Demo 2: Agent-backed YAML (opt-in with --live)", LiveDemoSkippedAsync)));

async Task RunOrderWorkflowAsync()
{
    string workflowPath = Path.Combine(AppContext.BaseDirectory, "Workflows", "order-processing.yaml");
    Workflow workflow = DeclarativeWorkflowBuilder.Build<string>(workflowPath, options);

    string[] amounts = ["50", "500", "1500"];
    foreach (string amount in amounts)
    {
        await using Run run = await InProcessExecution.RunAsync(workflow, amount);
        PrintOutputs(run.NewEvents, $"order {amount}");
    }
}

async Task RunSupportWorkflowAsync()
{
    string workflowPath = Path.Combine(AppContext.BaseDirectory, "Workflows", "support-triage.yaml");
    Workflow workflow = DeclarativeWorkflowBuilder.Build<string>(workflowPath, options);

    string[] questions =
    [
        "I was charged twice for my subscription.",
        "The app crashes when I open settings.",
        "Something is not right.",
    ];
    foreach (string question in questions)
    {
        Ui.User(question);
        await using Run run = await InProcessExecution.RunAsync(workflow, question);
        PrintOutputs(run.NewEvents, "workflow");
    }
}

Task LiveDemoSkippedAsync()
{
    Ui.Warn("Skipped to keep the default run offline. Use --live to call the configured model.");
    return Task.CompletedTask;
}

static void PrintOutputs(IEnumerable<WorkflowEvent> source, string label)
{
    List<WorkflowEvent> events = [.. source];
    if (events.OfType<ExecutorFailedEvent>().FirstOrDefault() is { } failed)
    {
        Ui.Warn($"Executor {failed.ExecutorId} exception: {failed.Data}");
        throw failed.Data ?? new InvalidOperationException($"{failed.ExecutorId} failed");
    }
    if (events.OfType<WorkflowErrorEvent>().FirstOrDefault() is { } error)
    {
        Ui.Warn($"Workflow exception: {error.Exception}");
        throw error.Exception ?? new InvalidOperationException("Declarative workflow failed");
    }

    foreach (MessageActivityEvent activity in events.OfType<MessageActivityEvent>())
        Ui.Agent(label, activity.Message);
    foreach (WorkflowOutputEvent output in events.OfType<WorkflowOutputEvent>())
    {
        string? text = output.As<string>();
        if (!string.IsNullOrWhiteSpace(text)) Ui.Agent(label, text);
    }

    foreach (DeclarativeActionInvokedEvent action in events.OfType<DeclarativeActionInvokedEvent>())
        Ui.Info($"▶ YAML action: {action.ActionType} (id={action.ActionId})");
}

/// <summary>
/// Small in-memory adapter for learning. Production deployments should persist
/// sessions/messages and enforce tenant access in the provider implementation.
/// </summary>
internal sealed class LocalAgentProvider(IReadOnlyDictionary<string, AIAgent> agents) : ResponseAgentProvider
{
    private readonly Dictionary<string, Conversation> _conversations = new(StringComparer.Ordinal);

    public override Task<string> CreateConversationAsync(CancellationToken cancellationToken) =>
        Task.FromResult(CreateConversation());

    public override Task<ChatMessage> CreateMessageAsync(
        string conversationId, ChatMessage conversationMessage, CancellationToken cancellationToken)
    {
        Conversation conversation = GetConversation(conversationId);
        conversationMessage.MessageId ??= Guid.NewGuid().ToString("N");
        conversation.Messages.Add(conversationMessage);
        return Task.FromResult(conversationMessage);
    }

    public override Task<ChatMessage> GetMessageAsync(
        string conversationId, string messageId, CancellationToken cancellationToken)
    {
        ChatMessage? message = GetConversation(conversationId).Messages
            .FirstOrDefault(item => item.MessageId == messageId);
        return message is null
            ? Task.FromException<ChatMessage>(new KeyNotFoundException($"Message '{messageId}' was not found."))
            : Task.FromResult(message);
    }

    public override async IAsyncEnumerable<AgentResponseUpdate> InvokeAgentAsync(
        string agentId,
        string? agentVersion,
        string? conversationId,
        IEnumerable<ChatMessage>? messages,
        IDictionary<string, object?>? inputArguments,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!agents.TryGetValue(agentId, out AIAgent? agent))
            throw new KeyNotFoundException($"No local agent is registered as '{agentId}'.");

        Conversation conversation = conversationId is null ? new Conversation() : GetConversation(conversationId);
        if (!conversation.Sessions.TryGetValue(agentId, out AgentSession? session))
        {
            session = await agent.CreateSessionAsync(cancellationToken);
            conversation.Sessions.Add(agentId, session);
        }

        var responseText = new StringBuilder();
        await foreach (AgentResponseUpdate update in agent.RunStreamingAsync(
            messages ?? [], session, cancellationToken: cancellationToken))
        {
            responseText.Append(update.Text);
            yield return update;
        }

        if (responseText.Length > 0)
        {
            conversation.Messages.Add(new ChatMessage(ChatRole.Assistant, responseText.ToString())
            {
                MessageId = Guid.NewGuid().ToString("N"),
                AuthorName = agent.Name,
            });
        }
    }

    public override async IAsyncEnumerable<ChatMessage> GetMessagesAsync(
        string conversationId,
        int? limit,
        string? after,
        string? before,
        bool newestFirst,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Conversation conversation = GetConversation(conversationId);
        IEnumerable<ChatMessage> messages = conversation.Messages;
        if (!string.IsNullOrEmpty(after))
        {
            int index = conversation.Messages.FindIndex(message => message.MessageId == after);
            messages = index < 0 ? [] : conversation.Messages.Skip(index + 1);
        }
        if (!string.IsNullOrEmpty(before))
        {
            int index = conversation.Messages.FindIndex(message => message.MessageId == before);
            messages = index < 0 ? [] : messages.Take(index);
        }
        if (newestFirst) messages = messages.Reverse();
        if (limit is int count) messages = messages.Take(count);

        foreach (ChatMessage message in messages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return message;
        }
        await Task.CompletedTask;
    }

    private string CreateConversation()
    {
        string id = Guid.NewGuid().ToString("N");
        _conversations.Add(id, new Conversation());
        return id;
    }

    private Conversation GetConversation(string id)
    {
        if (!_conversations.TryGetValue(id, out Conversation? conversation))
            throw new KeyNotFoundException($"Conversation '{id}' was not found.");
        return conversation;
    }

    private sealed class Conversation
    {
        public List<ChatMessage> Messages { get; } = [];
        public Dictionary<string, AgentSession> Sessions { get; } = new(StringComparer.Ordinal);
    }
}
