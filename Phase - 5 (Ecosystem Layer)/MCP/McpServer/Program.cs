// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 5 · MCP SERVER — expose your own tools over the Model Context Protocol  ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    [KernelFunction] plugins that only YOUR app could call.                     ║
// ║                                                                              ║
// ║  WHAT CHANGES WITH MCP — tools become a separate, reusable SERVER that any    ║
// ║  MCP client can use (MAF agents, VS Code Copilot, Claude Desktop, …):         ║
// ║    [McpServerToolType] class + [McpServerTool] methods  ≈  a plugin           ║
// ║    AddMcpServer().WithStdioServerTransport().WithTools<T>()                   ║
// ║    stdio transport = the client starts this exe and talks over stdin/stdout.  ║
// ║    ⚠ stdout IS the protocol channel → all logging must go to stderr.          ║
// ║                                                                              ║
// ║  You don't run this project directly — 'McpClient' launches it.               ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

// stdout carries JSON-RPC messages, so route every log line to stderr.
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services
    .AddMcpServer(o => o.ServerInfo = new() { Name = "contoso-library", Version = "1.0.0" })
    .WithStdioServerTransport()
    .WithTools<LibraryTools>();

await builder.Build().RunAsync();

/// <summary>A toy library catalogue exposed as MCP tools.</summary>
[McpServerToolType]
public sealed class LibraryTools
{
    private static readonly Dictionary<string, (string Author, bool Available)> Books = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Dune"] = ("Frank Herbert", true),
        ["Neuromancer"] = ("William Gibson", false),
        ["The Hobbit"] = ("J.R.R. Tolkien", true),
    };

    [McpServerTool, Description("Lists every book in the library catalogue.")]
    public static string ListBooks() => string.Join("\n", Books.Select(b => $"{b.Key} by {b.Value.Author}"));

    [McpServerTool, Description("Checks whether a book is available to borrow.")]
    public static string CheckAvailability([Description("Exact book title")] string title) =>
        Books.TryGetValue(title, out var book)
            ? $"'{title}' is {(book.Available ? "AVAILABLE" : "CHECKED OUT")}."
            : $"'{title}' is not in the catalogue.";
}
