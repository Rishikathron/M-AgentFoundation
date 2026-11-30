// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 2 · 02 — DEPENDENCY INJECTION                                           ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    services.AddKernel(); services.AddOpenAIChatCompletion(...);               ║
// ║    plugins with constructor-injected services, kernel.Plugins.AddFromType<T>. ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    • Agents are plain objects → register them like any other service.         ║
// ║    • Register IChatClient once; build agents from it in factories.            ║
// ║    • Tool classes get their dependencies through the constructor; their       ║
// ║      methods become tools with AIFunctionFactory.Create(instance.Method).     ║
// ║    • Keyed services = several named agents in one container.                 ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Build the container and resolve keyed agents (no model call)            ║
// ║    2. An agent whose tool uses an injected repository                        ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

Ui.Title("Phase 2 · 02 — Dependency injection");

// ── Composition root (in ASP.NET Core this is builder.Services in Program.cs) ───────────
var services = new ServiceCollection();

services.AddSingleton<IChatClient>(_ => AIClients.CreateChatClient());   // 1 shared model client
services.AddSingleton<IOrderRepository, InMemoryOrderRepository>();      // business service
services.AddSingleton<OrderTools>();                                      // tool class (gets repo injected)

services.AddKeyedSingleton<AIAgent>("support", (sp, _) =>
{
    var tools = sp.GetRequiredService<OrderTools>();
    return sp.GetRequiredService<IChatClient>().AsAIAgent(
        name: "SupportAgent",
        description: "Answers questions about existing orders.",
        instructions: "You are customer support. Use the tools to look up orders. Answer in one or two sentences.",
        tools: [AIFunctionFactory.Create(tools.GetOrderStatus), AIFunctionFactory.Create(tools.GetOrdersForCustomer)]);
});

services.AddKeyedSingleton<AIAgent>("sales", (sp, _) =>
    sp.GetRequiredService<IChatClient>().AsAIAgent(
        name: "SalesAgent",
        description: "Recommends products.",
        instructions: "You recommend products. Be brief."));

await using ServiceProvider provider = services.BuildServiceProvider();

await Ui.RunDemosAsync(
    ("Demo 1: Resolve keyed agents from the container", ResolveAsync),
    ("Demo 2: Tool backed by an injected repository", UseToolAsync));

Task ResolveAsync()
{
    foreach (string key in new[] { "support", "sales" })
    {
        AIAgent agent = provider.GetRequiredKeyedService<AIAgent>(key);
        Ui.Info($"key '{key}' → {agent.Name}: {agent.Description}");
    }

    // Singletons: you get the SAME agent instance each time (agents are stateless; state lives in sessions).
    bool same = ReferenceEquals(provider.GetRequiredKeyedService<AIAgent>("support"), provider.GetRequiredKeyedService<AIAgent>("support"));
    Ui.Info($"Same instance on second resolve: {same}");
    return Task.CompletedTask;
}

async Task UseToolAsync()
{
    AIAgent support = provider.GetRequiredKeyedService<AIAgent>("support");

    const string question = "What's the status of order 1002?";
    Ui.User(question);
    AgentResponse response = await support.RunAsync(question);
    Ui.ToolTrace(response.Messages);
    Ui.Agent(support.Name!, response.Text);

    var repo = (InMemoryOrderRepository)provider.GetRequiredService<IOrderRepository>();
    Ui.Info($"Repository lookups performed: {repo.Lookups}");
}

// ── Business layer: knows nothing about AI ────────────────────────────────────────────
public sealed record Order(int Id, string Customer, string Item, string Status);

public interface IOrderRepository
{
    Order? Find(int id);
    IReadOnlyList<Order> ForCustomer(string customer);
}

public sealed class InMemoryOrderRepository : IOrderRepository
{
    private readonly List<Order> _orders =
    [
        new(1001, "asha", "Laptop", "Delivered"),
        new(1002, "asha", "Headphones", "Shipped — arriving Friday"),
        new(1003, "vikram", "Monitor", "Processing"),
    ];

    public int Lookups { get; private set; }

    public Order? Find(int id) { Lookups++; return _orders.FirstOrDefault(o => o.Id == id); }
    public IReadOnlyList<Order> ForCustomer(string customer) { Lookups++; return _orders.Where(o => o.Customer.Equals(customer, StringComparison.OrdinalIgnoreCase)).ToList(); }
}

// ── AI layer: a tool class with constructor injection (≈ an SK plugin class) ─────────
public sealed class OrderTools(IOrderRepository repository)
{
    [Description("Gets the status of an order by its numeric id.")]
    public string GetOrderStatus([Description("Order id, e.g. 1001")] int orderId) =>
        repository.Find(orderId) is { } o ? $"Order {o.Id} ({o.Item}): {o.Status}" : $"Order {orderId} not found";

    [Description("Lists all orders for a customer name.")]
    public string GetOrdersForCustomer([Description("Customer name")] string customer) =>
        string.Join("; ", repository.ForCustomer(customer).Select(o => $"{o.Id} {o.Item} ({o.Status})")) is { Length: > 0 } s ? s : "No orders";
}
