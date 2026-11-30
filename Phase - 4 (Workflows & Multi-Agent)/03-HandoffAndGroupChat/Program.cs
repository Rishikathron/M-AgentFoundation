// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 4 · 03 — HANDOFF & GROUP CHAT ORCHESTRATION                              ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    HandoffOrchestration (OrchestrationHandoffs.StartWith(..).Add(..)),        ║
// ║    GroupChatOrchestration + RoundRobinGroupChatManager { MaximumInvocationCount }║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    HANDOFF   AgentWorkflowBuilder.CreateHandoffBuilderWith(triage)            ║
// ║                .WithHandoffs(triage, [expertA, expertB])                     ║
// ║                .WithHandoffs([expertA, expertB], triage)  .Build()           ║
// ║              → each agent gets "handoff_to_X" tools; the model decides who   ║
// ║                takes over. Control really MOVES to the other agent.          ║
// ║    GROUP CHAT AgentWorkflowBuilder.CreateGroupChatBuilderWith(               ║
// ║                agents => new RoundRobinGroupChatManager(agents){ MaximumIterationCount }) ║
// ║                .AddParticipants(a, b).Build()                                ║
// ║              → a manager picks the next speaker; all share one conversation. ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Handoff: a triage agent routes a question to the right tutor           ║
// ║    2. Group chat: Writer and Critic take turns (round robin, 2 turns)        ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

Ui.Title("Phase 4 · 03 — Handoff & group chat");

IChatClient chatClient = AIClients.CreateChatClient();

await Ui.RunDemosAsync(
    ("Demo 1: Handoff (triage → specialist)", HandoffAsync),
    ("Demo 2: Group chat (round robin)", GroupChatAsync));

async Task HandoffAsync()
{
    AIAgent triage = chatClient.AsAIAgent(name: "Triage",
        description: "Routes the student to the right tutor.",
        instructions: "You never answer questions yourself. ALWAYS hand off: history questions to HistoryTutor, math questions to MathTutor.");
    AIAgent math = chatClient.AsAIAgent(name: "MathTutor",
        description: "Specialist for math questions.",
        instructions: "You are a math tutor. Answer in at most two sentences.");
    AIAgent history = chatClient.AsAIAgent(name: "HistoryTutor",
        description: "Specialist for history questions.",
        instructions: "You are a history tutor. Answer in at most two sentences.");

    Workflow workflow = AgentWorkflowBuilder.CreateHandoffBuilderWith(triage)
        .WithHandoffs(triage, [math, history])      // triage may hand off to either tutor
        .WithHandoffs([math, history], triage)      // tutors may hand back to triage
        .Build();

    await RunAndPrintAsync(workflow, "Who was the first emperor of Rome?");
}

async Task GroupChatAsync()
{
    AIAgent writer = chatClient.AsAIAgent(name: "Writer",
        instructions: "You write a short tagline (max 12 words) for an eco-friendly coffee shop. If you received feedback, improve the tagline.");
    AIAgent critic = chatClient.AsAIAgent(name: "Critic",
        instructions: "You critique the latest tagline in ONE sentence with one concrete suggestion.");

    Workflow workflow = AgentWorkflowBuilder
        .CreateGroupChatBuilderWith(agents => new RoundRobinGroupChatManager(agents) { MaximumIterationCount = 2 })
        .AddParticipants(writer, critic)
        .Build();

    await RunAndPrintAsync(workflow, "Create a tagline for 'Green Bean Café'.");
}

static async Task RunAndPrintAsync(Workflow workflow, string input)
{
    Ui.User(input);
    await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, new List<ChatMessage> { new(ChatRole.User, input) });
    await run.TrySendMessageAsync(new TurnToken(emitEvents: true));

    string? lastSpeaker = null;
    await foreach (WorkflowEvent evt in run.WatchStreamAsync())
    {
        switch (evt)
        {
            case AgentResponseUpdateEvent update:
                if (update.ExecutorId != lastSpeaker) { lastSpeaker = update.ExecutorId; Ui.Info($"🎙  {update.ExecutorId.Split('_')[0]} is working…"); }
                break;
            case WorkflowOutputEvent output when output.Is(out List<ChatMessage>? messages):
                foreach (ChatMessage m in messages!.Where(m => m.Role == ChatRole.Assistant))
                {
                    foreach (var call in m.Contents.OfType<FunctionCallContent>()) Ui.Info($"   ↪ {m.AuthorName} called {call.Name}");
                    if (!string.IsNullOrWhiteSpace(m.Text)) Ui.Agent(m.AuthorName ?? "agent", m.Text);
                }
                break;
            case WorkflowErrorEvent error:
                throw error.Exception ?? new InvalidOperationException("Workflow failed");
        }
    }
}
