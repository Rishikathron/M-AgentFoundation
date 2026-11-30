// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 2 · 03 — CHAT HISTORY MANAGEMENT (reducers / token budgeting)          ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    ChatHistoryTruncationReducer / ChatHistorySummarizationReducer,            ║
// ║    await history.ReduceAsync(...).                                            ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    • A ChatHistoryProvider decides where history lives. The default is        ║
// ║      InMemoryChatHistoryProvider (stored inside the AgentSession).            ║
// ║    • Reducers come from Microsoft.Extensions.AI (IChatReducer):               ║
// ║        MessageCountingChatReducer  → keep the last N messages                 ║
// ║        SummarizingChatReducer      → summarize old messages with the model    ║
// ║    • Plug a reducer into the provider and the agent applies it automatically. ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. MessageCountingChatReducer on its own (no model call)                   ║
// ║    2. An agent whose history is trimmed automatically                         ║
// ║    3. SummarizingChatReducer — compress old turns into a summary             ║
// ║    4. Export the stored history to JSON (no model call)                       ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.Text.Json;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 2 · 03 — Chat history management");

IChatClient chatClient = AIClients.CreateChatClient();

// A long, fake conversation used by all demos (so we don't spend model calls building it).
List<ChatMessage> longConversation =
[
    new(ChatRole.User, "Hi, I'm planning a trip to Japan in April."),
    new(ChatRole.Assistant, "Great! April is cherry blossom season."),
    new(ChatRole.User, "My budget is 2000 USD for 10 days."),
    new(ChatRole.Assistant, "That's doable if you use hostels and a JR Pass."),
    new(ChatRole.User, "I love food markets and temples."),
    new(ChatRole.Assistant, "Visit Nishiki Market in Kyoto and Senso-ji in Tokyo."),
    new(ChatRole.User, "I'm vegetarian, by the way."),
    new(ChatRole.Assistant, "Look for shojin ryori — Buddhist vegetarian cuisine."),
    new(ChatRole.User, "Should I go to Osaka too?"),
    new(ChatRole.Assistant, "Yes, Osaka is 15 minutes from Kyoto by train."),
];

InMemoryChatHistoryProvider? historyProvider = null;
AgentSession? session = null;

await Ui.RunDemosAsync(
    ("Demo 1: MessageCountingChatReducer by itself", CountingReducerAsync),
    ("Demo 2: Agent with automatic history trimming", AgentWithReducerAsync),
    ("Demo 3: SummarizingChatReducer", SummarizingReducerAsync),
    ("Demo 4: Export the stored history", ExportAsync));

async Task CountingReducerAsync()
{
    IChatReducer reducer = new MessageCountingChatReducer(targetCount: 4);
    IEnumerable<ChatMessage> reduced = await reducer.ReduceAsync(longConversation, CancellationToken.None);

    Ui.Info($"Before: {longConversation.Count} messages → after: {reduced.Count()} messages");
    foreach (var m in reduced) Ui.Info($"   kept [{m.Role}] {m.Text}");
}

async Task AgentWithReducerAsync()
{
    // The provider owns the history. Reducer runs before messages are sent to the model.
    historyProvider = new InMemoryChatHistoryProvider(new InMemoryChatHistoryProviderOptions
    {
        ChatReducer = new MessageCountingChatReducer(targetCount: 4),
        ReducerTriggerEvent = InMemoryChatHistoryProviderOptions.ChatReducerTriggerEvent.BeforeMessagesRetrieval,
    });

    AIAgent agent = chatClient.AsAIAgent(new ChatClientAgentOptions
    {
        Name = "TripPlanner",
        ChatOptions = new ChatOptions { Instructions = "You are a travel planner. Answer in at most two sentences." },
        ChatHistoryProvider = historyProvider,
    });

    session = await agent.CreateSessionAsync();
    historyProvider.SetMessages(session, [.. longConversation]);   // pretend these 10 turns already happened
    Ui.Info($"Session history before the run: {historyProvider.GetMessages(session).Count} messages");

    // Only the last 4 messages (+ this question) reach the model, so early facts (budget) are forgotten.
    const string question = "Remind me: what's my budget, and am I vegetarian?";
    Ui.User(question);
    AgentResponse response = await agent.RunAsync(question, session);
    Ui.Agent(agent.Name!, response.Text);
    Ui.Info("Note: the budget was in message #3, which the reducer dropped — the agent may not know it. " +
            "The vegetarian fact (message #7) was kept. That is the trade-off of truncation.");
    Ui.Info($"Session history after the run: {historyProvider.GetMessages(session).Count} messages stored");
}

async Task SummarizingReducerAsync()
{
    // Keeps the most recent messages and asks the model to summarize everything older.
    var reducer = new SummarizingChatReducer(chatClient, targetCount: 2, threshold: 2);
    List<ChatMessage> reduced = [.. await reducer.ReduceAsync(longConversation, CancellationToken.None)];

    Ui.Info($"Before: {longConversation.Count} messages → after: {reduced.Count} messages");
    foreach (var m in reduced) Ui.Info($"   [{m.Role}] {Shorten(m.Text, 300)}");
}

async Task ExportAsync()
{
    if (historyProvider is null || session is null) throw new InvalidOperationException("Demo 2 must run first.");

    // GetMessages gives you the raw history — store it anywhere (DB, blob, file).
    List<ChatMessage> messages = historyProvider.GetMessages(session);
    string path = Path.Combine(AppContext.BaseDirectory, "history.json");
    await File.WriteAllTextAsync(path, JsonSerializer.Serialize(messages, AIJsonUtilities.DefaultOptions));
    Ui.Info($"Wrote {messages.Count} messages to {Path.GetFileName(path)} ({new FileInfo(path).Length} bytes)");
}

static string Shorten(string text, int max) => text.Length <= max ? text : text[..max] + "…";
