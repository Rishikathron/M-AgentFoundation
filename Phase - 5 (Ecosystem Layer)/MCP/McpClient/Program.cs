// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 5 · MCP CLIENT — give a MAF agent tools that live in an MCP server       ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    kernel.Plugins.AddFromFunctions("x", mcpTools.Select(t => t.AsKernelFunction())) ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF — no conversion needed:                                  ║
// ║    McpClient.CreateAsync(new StdioClientTransport(...))  → connect            ║
// ║    await client.ListToolsAsync()  → IList<McpClientTool>                      ║
// ║    McpClientTool IS an AIFunction → pass straight to AsAIAgent(tools: [...])  ║
// ║    (HttpClientTransport works the same for remote / hosted MCP servers.)      ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Start the server, discover its tools (no model call)                    ║
// ║    2. Call an MCP tool directly — like any AIFunction (no model call)         ║
// ║    3. An agent that uses the MCP tools to answer a question                   ║
// ║  Build McpServer first:  dotnet build ..\McpServer                            ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;

Ui.Title("Phase 5 · MCP client");

// Locate the server project next to this one and launch it over stdio.
string serverProject = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "McpServer"));
var transport = new StdioClientTransport(new StdioClientTransportOptions
{
    Name = "contoso-library",
    Command = "dotnet",
    Arguments = ["run", "--project", serverProject, "--no-build"],
});

await using McpClient mcp = await McpClient.CreateAsync(transport);
IList<McpClientTool> tools = await mcp.ListToolsAsync();

await Ui.RunDemosAsync(
    ("Demo 1: Discover tools", DiscoverAsync),
    ("Demo 2: Call an MCP tool directly", CallDirectAsync),
    ("Demo 3: Agent using MCP tools", AgentAsync));

Task DiscoverAsync()
{
    Ui.Info($"Connected to: {mcp.ServerInfo?.Name} v{mcp.ServerInfo?.Version}");
    foreach (McpClientTool tool in tools)
        Ui.Info($"🔧 {tool.Name,-18} {tool.Description}");
    return Task.CompletedTask;
}

async Task CallDirectAsync()
{
    // McpClientTool is an AIFunction, so the normal AIFunction API works.
    AIFunction check = tools.Single(t => t.Name == "check_availability");
    object? result = await check.InvokeAsync(new AIFunctionArguments { ["title"] = "Dune" });
    Ui.Info($"check_availability(title: Dune) → {result}");
}

async Task AgentAsync()
{
    AIAgent agent = AIClients.CreateChatClient().AsAIAgent(
        name: "Librarian",
        instructions: "You are a librarian. Use the tools to answer. Reply in one sentence.",
        tools: [.. tools]);

    const string question = "Is Neuromancer available to borrow?";
    Ui.User(question);
    AgentResponse response = await agent.RunAsync(question);
    Ui.ToolTrace(response.Messages);
    Ui.Agent(agent.Name!, response.Text);
}
