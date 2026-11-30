# PHASE 5 · MCP CLIENT — give a MAF agent tools that live in an MCP server

> Part of the **MAF learning path** — see the [root README](../../../README.md) for the full roadmap and the [CHEATSHEET](../../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   kernel.Plugins.AddFromFunctions("x", mcpTools.Select(t => t.AsKernelFunction()))

 WHAT CHANGES IN MAF — no conversion needed:
   McpClient.CreateAsync(new StdioClientTransport(...))  → connect
   await client.ListToolsAsync()  → IList<McpClientTool>
   McpClientTool IS an AIFunction → pass straight to AsAIAgent(tools: [...])
   (HttpClientTransport works the same for remote / hosted MCP servers.)

 DEMOS
   1. Start the server, discover its tools (no model call)
   2. Call an MCP tool directly — like any AIFunction (no model call)
   3. An agent that uses the MCP tools to answer a question
 Build McpServer first:  dotnet build ..\McpServer
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 5 (Ecosystem Layer)\MCP\McpClient"
```



| | |
|---|---|
| Live model requests (first run) | ~2 (demos 1–2 offline) |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
