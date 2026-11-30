// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 4 · 10 — DYNAMIC AGENT SELECTION (registry + policy + dispatch)         ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    GroupChatManager selects a next speaker; handoff routes between fixed agents║
// ║    using model tool calls.                                                     ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    An agent registry is application code: stable ids, descriptions,          ║
// ║    capabilities, permissions and a resolver. A router may suggest an id,    ║
// ║    but deterministic policy validates it before an agent is invoked.         ║
// ║                                                                              ║
// ║  PRODUCTION SAFETY                                                             ║
// ║    • Allow-list ids; do not let an LLM invent arbitrary tools/agents.         ║
// ║    • Low confidence, unknown ids or router failure → generalist/human route. ║
// ║    • Tenant authorization belongs in the registry/resolver, not the prompt.  ║
// ║    • This is agent selection, not round-robin chat or handoff (lesson 03).     ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Registry/capability lookup + fallback policy (offline)                  ║
// ║    2. LLM picks a registry id, policy validates, selected agent answers       ║
// ║       Opt-in with --live (uses the configured model/quota).                   ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 4 · 10 — Dynamic agent selection");

var catalog = new AgentCatalog(
[
    new AgentDefinition("Billing", "Subscription charges, invoices, refunds.", "charge", "subscription", "invoice", "refund"),
    new AgentDefinition("Technical", "App errors, outages, crashes, API issues.", "error", "outage", "crash", "API"),
    new AgentDefinition("Account", "Profile, password and account access.", "email", "password", "profile", "sign in"),
]);

IChatClient chatClient = AIClients.CreateChatClient();
AIAgent router = chatClient.AsAIAgent(name: "AgentRouter",
    instructions: "Choose the best specialist from the supplied registry. Return only the exact registry id and confidence 0..1. If no fit, use Generalist.");
AIAgent generalist = chatClient.AsAIAgent(name: "Generalist",
    instructions: "Help the customer. If you cannot resolve the request, say what information a human support agent needs.");
Dictionary<string, AIAgent> agents = new(StringComparer.Ordinal)
{
    ["Billing"] = chatClient.AsAIAgent(name: "BillingSpecialist", instructions: "Help with billing. Never claim a refund has been issued; explain next steps."),
    ["Technical"] = chatClient.AsAIAgent(name: "TechnicalSpecialist", instructions: "Troubleshoot technical issues. Ask for safe diagnostics; never request passwords or secrets."),
    ["Account"] = chatClient.AsAIAgent(name: "AccountSpecialist", instructions: "Help with account access and profile changes. Never request a password."),
    ["Generalist"] = generalist,
};

await Ui.RunDemosAsync(
    ("Demo 1: Registry and deterministic policy (offline)", RegistryAsync),
    (args.Contains("--live", StringComparer.OrdinalIgnoreCase)
        ? ("Demo 2: LLM routing + selected specialist", LiveRoutingAsync)
        : ("Demo 2: LLM routing (opt-in with --live)", LiveDemoSkippedAsync)));

Task RegistryAsync()
{
    string[] questions =
    [
        "I was charged twice this month.",
        "The API returns a 503 error.",
        "I need to change my account email.",
        "I have an unusual request.",
    ];

    foreach (string question in questions)
    {
        string? route = catalog.RouteByKeywords(question);
        AgentDefinition selected = catalog.Resolve(route, confidence: route is null ? 0.2 : 0.95, minimumConfidence: 0.6);
        Ui.Info($"\"{question}\" → {selected.Id} ({selected.Capabilities})");
    }

    Ui.Info("Registry ids are an allow-list. A missing or low-confidence route resolves to Generalist.");
    return Task.CompletedTask;
}

Task LiveDemoSkippedAsync()
{
    Ui.Warn("Skipped to keep the default run offline. Use --live to call the configured model.");
    return Task.CompletedTask;
}

async Task LiveRoutingAsync()
{
    string[] questions =
    [
        "I was charged twice for this month's subscription.",
        "The mobile app closes as soon as I open the camera.",
        "I cannot sign in after changing my email address.",
        "Something feels off, but I cannot explain it.",
    ];

    foreach (string question in questions)
    {
        RoutingDecision? decision = null;
        try
        {
            AgentResponse<RoutingDecision> response = await router.RunAsync<RoutingDecision>(
                $"""
                Available agents:
                {string.Join(Environment.NewLine, catalog.Definitions.Select(a => $"- {a.Id}: {a.Description}"))}
                - Generalist: handles unclear or out-of-scope requests.

                Customer message: {question}
                """);
            decision = response.Result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Ui.Warn($"Router unavailable ({ex.GetType().Name}); routing this request to Generalist.");
        }

        AgentDefinition selected = catalog.Resolve(decision?.AgentId, decision?.Confidence ?? 0, minimumConfidence: 0.6);
        if (!agents.TryGetValue(selected.Id, out AIAgent? agent))
            throw new InvalidOperationException($"Registry entry '{selected.Id}' has no agent implementation.");

        Ui.User(question);
        Ui.Info($"Selected: {selected.Id} (confidence {decision?.Confidence ?? 0:0.00}; {decision?.Reason ?? "fallback policy"})");
        try
        {
            AgentResponse answer = await agent.RunAsync(question);
            Ui.Agent(selected.Id, answer.Text);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Ui.Warn($"Selected agent call failed ({ex.GetType().Name}); no answer was generated. Check provider quota/configuration.");
        }
    }
}

public sealed record AgentDefinition(string Id, string Description, params string[] Keywords)
{
    public string Capabilities => string.Join(", ", Keywords);
}

[Description("A proposed agent id and how confident the router is.")]
public sealed record RoutingDecision(
    [property: Description("Exact allow-listed agent id, or Generalist")] string AgentId,
    [property: Description("Confidence from 0 to 1")] double Confidence,
    [property: Description("Short explanation for audit logs")] string Reason);

internal sealed class AgentCatalog(IEnumerable<AgentDefinition> definitions)
{
    private readonly Dictionary<string, AgentDefinition> _agents =
        definitions.ToDictionary(agent => agent.Id, StringComparer.Ordinal);

    public IReadOnlyCollection<AgentDefinition> Definitions => _agents.Values;

    public AgentDefinition Resolve(string? proposedId, double confidence, double minimumConfidence)
    {
        if (confidence >= minimumConfidence &&
            proposedId is not null &&
            _agents.TryGetValue(proposedId, out AgentDefinition? approved))
        {
            return approved;
        }

        return new AgentDefinition("Generalist", "Fallback for unclear or low-confidence requests.");
    }

    public string? RouteByKeywords(string message)
    {
        string normalized = message.ToLowerInvariant();
        return _agents.Values
            .Select(agent => (Agent: agent, Score: agent.Keywords.Count(keyword => normalized.Contains(keyword, StringComparison.OrdinalIgnoreCase))))
            .Where(item => item.Score > 0)
            .OrderByDescending(item => item.Score)
            .Select(item => item.Agent.Id)
            .FirstOrDefault();
    }
}
