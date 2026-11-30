// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 2 · 04 — MEMORY WITH CONTEXT PROVIDERS                                  ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    Kernel Memory / ISemanticTextMemory, or manually adding "facts" to the     ║
// ║    system prompt; Whiteboard/Mem0 providers in SK agents.                     ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    • AIContextProvider = a hook that runs around EVERY agent run:             ║
// ║        ProvideAIContextAsync  (before) → add Instructions / Messages / Tools  ║
// ║        StoreAIContextAsync    (after)  → see request + response, learn facts  ║
// ║    • Attach via ChatClientAgentOptions.AIContextProviders.                    ║
// ║    • Built-ins: TextSearchProvider (RAG, Phase 3), ChatHistoryMemoryProvider  ║
// ║      (vector store), Mem0, FileMemoryProvider... — all use this same hook.     ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Session A: the user tells the agent about themself                      ║
// ║    2. Look inside the long-term memory store (no model call)                  ║
// ║    3. Session B (brand new): the agent still knows the user                  ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 2 · 04 — Memory with context providers");

// Long-term memory lives OUTSIDE sessions (here: a dictionary; in real life: a DB / vector store).
var memoryStore = new UserMemoryStore();
const string userId = "user-42";

AIAgent agent = AIClients.CreateChatClient().AsAIAgent(new ChatClientAgentOptions
{
    Name = "Concierge",
    ChatOptions = new ChatOptions { Instructions = "You are a friendly concierge. Keep answers under 50 words." },
    AIContextProviders = [new UserProfileMemoryProvider(memoryStore, userId)],
});

await Ui.RunDemosAsync(
    ("Demo 1: Session A — the user introduces themself", SessionAAsync),
    ("Demo 2: What the memory provider learned", ShowMemoryAsync),
    ("Demo 3: Session B — a new conversation remembers", SessionBAsync));

async Task SessionAAsync()
{
    AgentSession sessionA = await agent.CreateSessionAsync();
    const string message = "Hello! My name is Priya. I am vegetarian and I live in Pune.";
    Ui.User(message);
    AgentResponse response = await agent.RunAsync(message, sessionA);
    Ui.Agent(agent.Name!, response.Text);
}

Task ShowMemoryAsync()
{
    foreach (var (key, value) in memoryStore.Get(userId)) Ui.Info($"{key,-8} = {value}");
    return Task.CompletedTask;
}

async Task SessionBAsync()
{
    // New session = empty chat history. Only the memory provider can bring the facts back.
    AgentSession sessionB = await agent.CreateSessionAsync();
    const string message = "Can you suggest a dinner place for me tonight? Greet me by name.";
    Ui.User(message);
    AgentResponse response = await agent.RunAsync(message, sessionB);
    Ui.Agent(agent.Name!, response.Text);

    if (response.Text.Contains("Priya", StringComparison.OrdinalIgnoreCase)) Ui.Info("✔ The new session knew the user's name via the memory provider.");
    else Ui.Warn("The model didn't use the name — check the injected instructions above.");
}

/// <summary>Simple long-term store: userId → facts.</summary>
public sealed class UserMemoryStore
{
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, string>> _facts = new();
    public IReadOnlyDictionary<string, string> Get(string userId) => _facts.GetOrAdd(userId, _ => new());
    public void Remember(string userId, string key, string value) => _facts.GetOrAdd(userId, _ => new())[key] = value;
}

/// <summary>
/// A custom memory provider.
///  • After each run it scans the user's messages for facts (here with regex, to keep it free and
///    deterministic; production systems often use an LLM extraction call or a service like Mem0).
///  • Before each run it injects the known facts as extra instructions.
/// </summary>
public sealed partial class UserProfileMemoryProvider(UserMemoryStore store, string userId) : AIContextProvider
{
    protected override ValueTask<AIContext> ProvideAIContextAsync(InvokingContext context, CancellationToken cancellationToken = default)
    {
        var facts = store.Get(userId);
        if (facts.Count == 0) return ValueTask.FromResult(new AIContext());

        string instructions = "Known facts about the user (from long-term memory): " +
                              string.Join("; ", facts.Select(f => $"{f.Key}: {f.Value}"));
        Console.ForegroundColor = ConsoleColor.DarkYellow;
        Console.WriteLine($"   [memory → prompt] {instructions}");
        Console.ResetColor();
        return ValueTask.FromResult(new AIContext { Instructions = instructions });
    }

    protected override ValueTask StoreAIContextAsync(InvokedContext context, CancellationToken cancellationToken = default)
    {
        foreach (ChatMessage message in context.RequestMessages.Where(m => m.Role == ChatRole.User))
        {
            if (NameRegex().Match(message.Text) is { Success: true } name) Remember("name", name.Groups[1].Value);
            if (CityRegex().Match(message.Text) is { Success: true } city) Remember("city", city.Groups[1].Value);
            if (message.Text.Contains("vegetarian", StringComparison.OrdinalIgnoreCase)) Remember("diet", "vegetarian");
        }
        return ValueTask.CompletedTask;
    }

    private void Remember(string key, string value)
    {
        store.Remember(userId, key, value);
        Console.ForegroundColor = ConsoleColor.DarkYellow;
        Console.WriteLine($"   [memory ← learned] {key} = {value}");
        Console.ResetColor();
    }

    [GeneratedRegex(@"my name is (\w+)", RegexOptions.IgnoreCase)] private static partial Regex NameRegex();
    [GeneratedRegex(@"I live in (\w+)", RegexOptions.IgnoreCase)] private static partial Regex CityRegex();
}
