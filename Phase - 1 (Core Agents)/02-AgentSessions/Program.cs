// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 1 · 02 — AGENT SESSIONS (multi-turn conversations)                      ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    ChatHistory history = new(); history.AddUserMessage(...);                   ║
// ║    or AgentThread / ChatHistoryAgentThread for agents.                         ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    • An AgentSession holds the conversation state for ONE conversation.        ║
// ║    • You never add messages yourself — pass the session to RunAsync and the    ║
// ║      agent stores the user + assistant messages in it.                         ║
// ║    • Sessions are serializable (JSON) → persist them in a DB / file / cache    ║
// ║      and resume the conversation later, even in another process.             ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Start a conversation in a session                                       ║
// ║    2. Serialize the session to JSON and restore it (no model call)            ║
// ║    3. Continue the conversation in the restored session                       ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.Text.Json;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 1 · 02 — Agent sessions");

AIAgent agent = AIClients.CreateChatClient().AsAIAgent(
    name: "Buddy",
    instructions: "You are a friendly assistant. Keep every answer under 40 words.");

AgentSession? session = null;
AgentSession? restored = null;
string sessionFile = Path.Combine(AppContext.BaseDirectory, "session.json");

await Ui.RunDemosAsync(
    ("Demo 1: Start a conversation in a session", StartAsync),
    ("Demo 2: Save and restore the session (JSON)", SaveAndRestoreAsync),
    ("Demo 3: Continue in the restored session", ContinueAsync));

async Task StartAsync()
{
    // A session is created BY the agent, because each agent type knows how to store its own state.
    session = await agent.CreateSessionAsync();

    const string message = "Hi! My name is Ravi and my favourite sport is cricket.";
    Ui.User(message);
    AgentResponse response = await agent.RunAsync(message, session);
    Ui.Agent(agent.Name!, response.Text);
}

async Task SaveAndRestoreAsync()
{
    if (session is null) throw new InvalidOperationException("Demo 1 must run first.");

    // 1) Serialize → JsonElement → file (could be Redis, SQL, Cosmos DB...).
    JsonElement json = await agent.SerializeSessionAsync(session);
    await File.WriteAllTextAsync(sessionFile, json.GetRawText());
    Ui.Info($"Saved session to {Path.GetFileName(sessionFile)} ({new FileInfo(sessionFile).Length} bytes)");
    Ui.Info("Preview: " + Truncate(json.GetRawText(), 220));

    // 2) Later (maybe another process): read the JSON back and rebuild the session.
    using JsonDocument doc = JsonDocument.Parse(await File.ReadAllTextAsync(sessionFile));
    restored = await agent.DeserializeSessionAsync(doc.RootElement.Clone());
    Ui.Info("Session restored from disk. Same conversation, brand new object.");

    // A brand-new session is empty — this is how you keep users/conversations isolated.
    AgentSession fresh = await agent.CreateSessionAsync();
    Ui.Info("Fresh session JSON: " + Truncate((await agent.SerializeSessionAsync(fresh)).GetRawText(), 120));
}

async Task ContinueAsync()
{
    if (restored is null) throw new InvalidOperationException("Demo 2 must run first.");

    // The restored session still contains turn 1, so the agent "remembers" Ravi + cricket.
    const string question = "What is my name and which sport do I like?";
    Ui.User(question);
    AgentResponse response = await agent.RunAsync(question, restored);
    Ui.Agent(agent.Name!, response.Text);

    bool remembered = response.Text.Contains("Ravi", StringComparison.OrdinalIgnoreCase);
    if (remembered) Ui.Info("✔ The agent remembered the earlier turn via the restored session.");
    else Ui.Warn("The model did not repeat the name — small models sometimes paraphrase.");
}

static string Truncate(string text, int max) => text.Length <= max ? text : text[..max] + "…";
