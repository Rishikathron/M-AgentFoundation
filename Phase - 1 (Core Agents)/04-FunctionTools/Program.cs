// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 1 · 04 — FUNCTION TOOLS                                                 ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    [KernelFunction, Description("...")] methods in a plugin class,            ║
// ║    kernel.Plugins.AddFromType<T>(), FunctionChoiceBehavior.Auto().            ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    • No plugins/[KernelFunction]. Any .NET method becomes a tool with          ║
// ║      AIFunctionFactory.Create(method). [Description] documents it.            ║
// ║    • Tools are passed to the agent (tools: [...]) — auto function calling is   ║
// ║      ON by default; the agent loops: model → tool → model → ... → answer.     ║
// ║    • Tool calls/results are visible as FunctionCallContent /                   ║
// ║      FunctionResultContent inside response.Messages.                          ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. What the model sees: tool name, description, JSON schema (no call)      ║
// ║    2. Invoke a tool directly, like a unit test (no model call)                ║
// ║    3. Let the agent pick and chain tools to answer a question                 ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 1 · 04 — Function tools");

// Turn plain C# methods into AI tools. The method name becomes the tool name.
AIFunction weatherTool = AIFunctionFactory.Create(TravelTools.GetWeather);
AIFunction currencyTool = AIFunctionFactory.Create(TravelTools.ConvertCurrency);
AIFunction timeTool = AIFunctionFactory.Create(TravelTools.GetLocalTime, name: "get_local_time");

await Ui.RunDemosAsync(
    ("Demo 1: What the model sees", ShowSchemaAsync),
    ("Demo 2: Call a tool directly", InvokeDirectlyAsync),
    ("Demo 3: The agent chooses and chains tools", AgentUsesToolsAsync));

Task ShowSchemaAsync()
{
    foreach (AIFunction tool in new[] { weatherTool, currencyTool, timeTool })
    {
        Ui.Info($"{tool.Name}: {tool.Description}");
        Ui.Info($"   schema: {tool.JsonSchema}");
    }
    return Task.CompletedTask;
}

async Task InvokeDirectlyAsync()
{
    // Tools are ordinary objects — you can test them without any model.
    object? result = await currencyTool.InvokeAsync(new AIFunctionArguments
    {
        ["amount"] = 100m,
        ["from"] = "USD",
        ["to"] = "INR",
    });
    Ui.Info($"ConvertCurrency(100, USD, INR) = {result}");
}

async Task AgentUsesToolsAsync()
{
    AIAgent agent = AIClients.CreateChatClient().AsAIAgent(
        name: "TravelAgent",
        instructions: "You are a travel assistant. Always use the tools for weather and money; never guess. Answer briefly.",
        tools: [weatherTool, currencyTool, timeTool]);

    const string question = "I'm flying to Paris. What's the weather there, and how much is 200 USD in EUR?";
    Ui.User(question);

    AgentResponse response = await agent.RunAsync(question);

    // Every model ↔ tool round trip is recorded in the response messages.
    Ui.ToolTrace(response.Messages);
    Ui.Agent(agent.Name!, response.Text);

    int calls = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().Count();
    if (calls == 0) Ui.Warn("The model answered without calling a tool (small models occasionally do this).");
}

/// <summary>Plain static methods — no base class, no attributes except [Description].</summary>
internal static class TravelTools
{
    private static readonly Dictionary<string, decimal> UsdRates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["USD"] = 1m, ["EUR"] = 0.92m, ["INR"] = 83.2m, ["GBP"] = 0.79m, ["JPY"] = 151.4m,
    };

    [Description("Gets the current weather for a city.")]
    public static string GetWeather([Description("City name, e.g. Paris")] string city) =>
        city.ToLowerInvariant() switch
        {
            "paris" => "Paris: 18°C, light rain",
            "london" => "London: 14°C, cloudy",
            "chennai" => "Chennai: 33°C, sunny",
            _ => $"{city}: 22°C, clear sky",
        };

    [Description("Converts an amount of money from one currency to another.")]
    public static decimal ConvertCurrency(
        [Description("Amount to convert")] decimal amount,
        [Description("ISO code of the source currency, e.g. USD")] string from,
        [Description("ISO code of the target currency, e.g. EUR")] string to)
    {
        if (!UsdRates.TryGetValue(from, out var fromRate) || !UsdRates.TryGetValue(to, out var toRate))
            throw new ArgumentException($"Unknown currency {from} or {to}");
        return Math.Round(amount / fromRate * toRate, 2);
    }

    [Description("Gets the current local time in a time zone, e.g. 'Europe/Paris'.")]
    public static string GetLocalTime([Description("IANA time zone id")] string timeZone)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        return TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).ToString("yyyy-MM-dd HH:mm");
    }
}
