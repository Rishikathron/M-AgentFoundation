// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 4 · 04 — AGENT AS A TOOL (hierarchical / "manager–worker" agents)      ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    Wrapping an agent in a KernelFunction / plugin so another agent can call   ║
// ║    it (AgentKernelPluginFactory.CreateFromAgents).                            ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    • One line: specialistAgent.AsAIFunction() → an AIFunction tool.           ║
// ║    • The orchestrator stays in control (unlike handoff): it calls the         ║
// ║      specialists, reads their answers, and writes the final reply.           ║
// ║    • The agent's Name/Description become the tool name/description, so       ║
// ║      write good descriptions — that is how the orchestrator chooses.         ║
// ║                                                                              ║
// ║  HANDOFF vs AGENT-AS-TOOL                                                     ║
// ║    Handoff        : control moves to the specialist (it talks to the user).   ║
// ║    Agent-as-tool  : the specialist is a subroutine; the orchestrator answers. ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Inspect the tool generated from an agent (no model call)                ║
// ║    2. An orchestrator delegates to a specialist agent                         ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 4 · 04 — Agent as a tool");

IChatClient chatClient = AIClients.CreateChatClient();

// Specialist with its OWN tool — nested tool calling works too.
AIAgent weatherExpert = chatClient.AsAIAgent(
    name: "WeatherExpert",
    description: "Answers questions about current weather in a city.",
    instructions: "Use GetWeather and answer in one sentence.",
    tools: [AIFunctionFactory.Create(WeatherService.GetWeather)]);

AIAgent packingExpert = chatClient.AsAIAgent(
    name: "PackingExpert",
    description: "Suggests what to pack given weather conditions.",
    instructions: "Suggest at most 3 items to pack, comma-separated.");

AIFunction weatherTool = weatherExpert.AsAIFunction();
AIFunction packingTool = packingExpert.AsAIFunction();

await Ui.RunDemosAsync(
    ("Demo 1: What an agent looks like as a tool", InspectAsync),
    ("Demo 2: Orchestrator delegating to a specialist", OrchestrateAsync));

Task InspectAsync()
{
    foreach (AIFunction tool in new[] { weatherTool, packingTool })
    {
        Ui.Info($"tool name   : {tool.Name}");
        Ui.Info($"description : {tool.Description}");
        Ui.Info($"schema      : {tool.JsonSchema}");
    }
    return Task.CompletedTask;
}

async Task OrchestrateAsync()
{
    AIAgent planner = chatClient.AsAIAgent(
        name: "TripPlanner",
        instructions: "You plan trips. To know the weather, ALWAYS ask the WeatherExpert tool. " +
                      "Then give a short final answer (max 2 sentences).",
        tools: [weatherTool, packingTool]);

    const string question = "I'm flying to Oslo tomorrow. What's the weather like there?";
    Ui.User(question);
    AgentResponse response = await planner.RunAsync(question);
    Ui.ToolTrace(response.Messages);
    Ui.Agent(planner.Name!, response.Text);
    Ui.Info($"Inner GetWeather calls made by the specialist: {WeatherService.Calls}");
}

public static class WeatherService
{
    public static int Calls;

    [Description("Gets the current weather for a city.")]
    public static string GetWeather([Description("City name")] string city)
    {
        Calls++;
        return city.Contains("oslo", StringComparison.OrdinalIgnoreCase) ? $"{city}: -3°C, snowing" : $"{city}: 22°C, sunny";
    }
}
