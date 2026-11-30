// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 1 · 03 — STREAMING                                                      ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    await foreach (var chunk in chat.GetStreamingChatMessageContentsAsync(..))  ║
// ║    await foreach (var item in agent.InvokeStreamingAsync(..))                  ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    • agent.RunStreamingAsync(...) → IAsyncEnumerable<AgentResponseUpdate>.     ║
// ║    • Each update has Text, Contents (text, tool calls, usage...), AuthorName. ║
// ║    • Updates can be merged into a normal AgentResponse with ToAgentResponse(). ║
// ║    • Sessions work exactly the same as with RunAsync.                         ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Stream tokens to the console + measure time-to-first-token              ║
// ║    2. Merge the collected updates into a single AgentResponse (no model call) ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.Diagnostics;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 1 · 03 — Streaming");

AIAgent agent = AIClients.CreateChatClient().AsAIAgent(
    name: "Storyteller",
    instructions: "You tell very short stories (max 80 words).");

List<AgentResponseUpdate> updates = [];

await Ui.RunDemosAsync(
    ("Demo 1: Stream the answer token by token", StreamAsync),
    ("Demo 2: Turn the updates into one AgentResponse", MergeAsync));

async Task StreamAsync()
{
    const string prompt = "Tell a short story about a robot learning to cook.";
    Ui.User(prompt);

    var stopwatch = Stopwatch.StartNew();
    TimeSpan? firstToken = null;
    Console.Write("🤖 Storyteller: ");

    await foreach (AgentResponseUpdate update in agent.RunStreamingAsync(prompt))
    {
        if (firstToken is null && !string.IsNullOrEmpty(update.Text)) firstToken = stopwatch.Elapsed;
        Console.Write(update.Text);   // print each chunk as soon as it arrives
        updates.Add(update);
    }

    Console.WriteLine();
    Ui.Info($"Chunks: {updates.Count} | first token after {firstToken?.TotalMilliseconds:N0} ms | total {stopwatch.ElapsedMilliseconds:N0} ms");
    Ui.Info("Tip: on a second run the answer comes from .maf-cache, so it streams almost instantly.");
}

Task MergeAsync()
{
    if (updates.Count == 0) throw new InvalidOperationException("Demo 1 must run first.");

    // Useful when you stream to a UI but still need the final message (to log it, evaluate it, store it...).
    AgentResponse merged = updates.ToAgentResponse();
    Ui.Info($"Merged into {merged.Messages.Count} message(s), {merged.Text.Length} characters.");
    Ui.Info($"Usage (if the provider reports it while streaming): in={merged.Usage?.InputTokenCount} out={merged.Usage?.OutputTokenCount}");
    return Task.CompletedTask;
}
