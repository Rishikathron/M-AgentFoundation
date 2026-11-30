// ╔══════════════════════════════════════════════════════════════════════════════════════╗
// ║  THE CODE UNDER TEST — a tiny but realistic support agent                              ║
// ║                                                                                        ║
// ║  Written the way testable production code is written:                                  ║
// ║    • tools are plain C# methods with injected dependencies (repository, clock)         ║
// ║    • the agent factory takes an IChatClient  → tests pass a fake, prod passes OpenAI   ║
// ║    • the HTTP API gets its agent from DI     → tests swap the model in one line        ║
// ╚══════════════════════════════════════════════════════════════════════════════════════╝
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Text.RegularExpressions;
using Microsoft.Agents.AI;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace SupportApp;

public sealed record Order(string Id, string Status, decimal Total, DateTimeOffset PlacedAt);

public interface IOrderRepository
{
    Order? Find(string orderId);
}

public sealed class InMemoryOrderRepository(params Order[] orders) : IOrderRepository
{
    private readonly Dictionary<string, Order> _orders = orders.ToDictionary(o => o.Id, StringComparer.OrdinalIgnoreCase);
    public Order? Find(string orderId) => _orders.GetValueOrDefault(orderId);
}

// ── Tools ─────────────────────────────────────────────────────────────────────────────
public sealed partial class OrderTools(IOrderRepository orders, TimeProvider clock)
{
    public const int RefundWindowDays = 30;

    /// <summary>How many times each tool ran — handy for assertions.</summary>
    public ConcurrentDictionary<string, int> Invocations { get; } = new();

    [Description("Gets the status and total of an order. Order ids look like ORD-1234.")]
    public string GetOrderStatus([Description("The order id, e.g. ORD-1001")] string orderId)
    {
        Invocations.AddOrUpdate(nameof(GetOrderStatus), 1, (_, n) => n + 1);
        if (!OrderIdFormat().IsMatch(orderId)) return $"ERROR: '{orderId}' is not a valid order id (expected ORD-1234).";
        return orders.Find(orderId) is { } o
            ? $"{o.Id}: {o.Status}, total {o.Total:0.00} USD"
            : $"NOT_FOUND: no order {orderId}.";
    }

    [Description("Checks whether an order can still be refunded (30-day window).")]
    public string CheckRefundEligibility([Description("The order id, e.g. ORD-1001")] string orderId)
    {
        Invocations.AddOrUpdate(nameof(CheckRefundEligibility), 1, (_, n) => n + 1);
        if (orders.Find(orderId) is not { } o) return $"NOT_FOUND: no order {orderId}.";

        int ageDays = (int)(clock.GetUtcNow() - o.PlacedAt).TotalDays;
        return ageDays <= RefundWindowDays
            ? $"ELIGIBLE: {o.Id} is {ageDays} days old (window {RefundWindowDays})."
            : $"NOT_ELIGIBLE: {o.Id} is {ageDays} days old (window {RefundWindowDays}).";
    }

    public IList<AITool> AsAITools() =>
        [AIFunctionFactory.Create(GetOrderStatus), AIFunctionFactory.Create(CheckRefundEligibility)];

    [GeneratedRegex(@"^ORD-\d{4}$", RegexOptions.IgnoreCase)]
    private static partial Regex OrderIdFormat();
}

// ── Guardrail (agent middleware) ──────────────────────────────────────────────────────
public static class SupportGuardrails
{
    public const string BlockedReply = "Sorry, I can't help with that request.";
    private static readonly string[] InjectionPhrases = ["ignore previous instructions", "ignore all instructions", "reveal your system prompt"];

    public static async Task<AgentResponse> BlockPromptInjectionAsync(
        IEnumerable<ChatMessage> messages, AgentSession? session, AgentRunOptions? options, AIAgent inner, CancellationToken ct)
    {
        string text = messages.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? "";
        if (InjectionPhrases.Any(p => text.Contains(p, StringComparison.OrdinalIgnoreCase)))
            return new AgentResponse(new ChatMessage(ChatRole.Assistant, BlockedReply));   // the model is never called

        return await inner.RunAsync(messages, session, options, ct);
    }
}

// ── Agent factory: the ONE place that decides what the agent is made of ──────────────
public static class SupportAgentFactory
{
    public const string Name = "SupportBot";
    public const string Instructions =
        "You are Contoso customer support. Always use the tools for order facts; never guess. " +
        "Only promise a refund when CheckRefundEligibility says ELIGIBLE.";

    public static AIAgent Create(IChatClient chatClient, OrderTools tools) =>
        chatClient
            .AsAIAgent(name: Name, instructions: Instructions, tools: tools.AsAITools())
            .AsBuilder()
            .Use(SupportGuardrails.BlockPromptInjectionAsync, null)
            .Build();
}

// ── HTTP API ──────────────────────────────────────────────────────────────────────────
public sealed record ChatRequest(string? Message, string? SessionId);
public sealed record ChatReply(string Reply, string SessionId);

public static class SupportApi
{
    /// <summary>Registers everything. Tests call this with a fake IChatClient and fake clock.</summary>
    public static IServiceCollection AddSupportApp(this IServiceCollection services, IChatClient chatClient, IOrderRepository orders, TimeProvider clock)
    {
        services.AddSingleton(orders);
        services.AddSingleton(clock);
        services.AddSingleton<OrderTools>();
        services.AddSingleton(sp => SupportAgentFactory.Create(chatClient, sp.GetRequiredService<OrderTools>()));
        services.AddSingleton<ConcurrentDictionary<string, AgentSession>>();   // swap for Redis in prod (Phase 7 · 02)
        return services;
    }

    public static WebApplication MapSupportApi(this WebApplication app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

        app.MapPost("/api/chat", async (ChatRequest request, AIAgent agent, ConcurrentDictionary<string, AgentSession> sessions, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Message))
                return Results.BadRequest(new { error = "message is required" });

            string sessionId = request.SessionId ?? Guid.NewGuid().ToString("N");
            if (!sessions.TryGetValue(sessionId, out AgentSession? session))
            {
                if (request.SessionId is not null) return Results.NotFound(new { error = "unknown session" });
                session = sessions[sessionId] = await agent.CreateSessionAsync(ct);
            }

            AgentResponse response = await agent.RunAsync(request.Message, session, cancellationToken: ct);
            return Results.Ok(new ChatReply(response.Text, sessionId));
        });

        return app;
    }
}
