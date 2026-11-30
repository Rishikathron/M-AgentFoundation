# PHASE 5 · MCP SERVER — expose your own tools over the Model Context Protocol

> Part of the **MAF learning path** — see the [root README](../../../README.md) for the full roadmap and the [CHEATSHEET](../../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   [KernelFunction] plugins that only YOUR app could call.

 WHAT CHANGES WITH MCP — tools become a separate, reusable SERVER that any
 MCP client can use (MAF agents, VS Code Copilot, Claude Desktop, …):
   [McpServerToolType] class + [McpServerTool] methods  ≈  a plugin
   AddMcpServer().WithStdioServerTransport().WithTools<T>()
   stdio transport = the client starts this exe and talks over stdin/stdout.
   ⚠ stdout IS the protocol channel → all logging must go to stderr.

 You don't run this project directly — 'McpClient' launches it.
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 5 (Ecosystem Layer)\MCP\McpServer"
```

This project is started automatically by `McpClient` over stdio — build it, then run the client.

| | |
|---|---|
| Live model requests (first run) | 0 (launched by McpClient) |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
