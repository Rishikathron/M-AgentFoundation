// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 4 · 02 — SEQUENTIAL & CONCURRENT ORCHESTRATION                           ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    SequentialOrchestration / ConcurrentOrchestration + InProcessRuntime,      ║
// ║    orchestration.InvokeAsync(task, runtime) → result.GetValueAsync().          ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    • Orchestrations are just pre-built WORKFLOWS of agent executors:          ║
// ║        AgentWorkflowBuilder.BuildSequential(agents)                          ║
// ║        AgentWorkflowBuilder.BuildConcurrent(agents, aggregator?)             ║
// ║    • Run them like any workflow. Agent executors wait for a TurnToken —       ║
// ║      send one to start the agents (emitEvents:true = stream their tokens).   ║
// ║    • Output = List<ChatMessage> (the conversation produced by the agents).   ║
// ║    • Tip: workflow.AsAIAgent() turns a whole workflow into ONE agent.         ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Sequential: Writer → Editor (each sees the previous output)             ║
// ║    2. Concurrent: two translators work in parallel on the same input          ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

Ui.Title("Phase 4 · 02 — Sequential & concurrent orchestration");

IChatClient chatClient = AIClients.CreateChatClient();

await Ui.RunDemosAsync(
    ("Demo 1: Sequential (pipeline of agents)", SequentialAsync),
    ("Demo 2: Concurrent (fan-out to agents)", ConcurrentAsync));

async Task SequentialAsync()
{
    AIAgent writer = chatClient.AsAIAgent(name: "Writer",
        instructions: "Write a two-sentence product description for the product the user names. Plain text only.");
    AIAgent editor = chatClient.AsAIAgent(name: "Editor",
        instructions: "Rewrite the previous assistant message to be punchier, at most 25 words. Output only the rewritten text.");

    Workflow workflow = AgentWorkflowBuilder.BuildSequential(writer, editor);
    await RunAndPrintAsync(workflow, "A solar-powered backpack for hikers");
}

async Task ConcurrentAsync()
{
    AIAgent french = chatClient.AsAIAgent(name: "French", instructions: "Translate the user's text to French. Output only the translation.");
    AIAgent spanish = chatClient.AsAIAgent(name: "Spanish", instructions: "Translate the user's text to Spanish. Output only the translation.");

    // Both agents receive the same input in the same super-step; the default aggregator
    // collects the last message of every agent into one list.
    Workflow workflow = AgentWorkflowBuilder.BuildConcurrent([french, spanish]);
    await RunAndPrintAsync(workflow, "Good morning! The meeting starts at ten.");
}

static async Task RunAndPrintAsync(Workflow workflow, string input)
{
    Ui.User(input);
    var counts = new Dictionary<string, int>();

    await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, new List<ChatMessage> { new(ChatRole.User, input) });
    await run.TrySendMessageAsync(new TurnToken(emitEvents: true));   // "agents, go!"

    await foreach (WorkflowEvent evt in run.WatchStreamAsync())
    {
        switch (evt)
        {
            case AgentResponseUpdateEvent update:   // streamed tokens (one event per chunk)
                counts[update.ExecutorId] = counts.GetValueOrDefault(update.ExecutorId) + 1;
                break;
            case WorkflowOutputEvent output when output.Is(out List<ChatMessage>? messages):
                foreach (ChatMessage m in messages!.Where(m => m.Role == ChatRole.Assistant))
                    Ui.Agent(m.AuthorName ?? "agent", m.Text);
                break;
            case WorkflowErrorEvent error:
                throw error.Exception ?? new InvalidOperationException("Workflow failed");
        }
    }
    Ui.Info("Streamed chunks per executor: " + string.Join(", ", counts.Select(c => $"{c.Key.Split('_')[0]}={c.Value}")));
}
