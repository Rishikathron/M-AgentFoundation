# PHASE 1 · 01 — YOUR FIRST AGENT

> Part of the **MAF learning path** — see the [root README](../../README.md) for the full roadmap and the [CHEATSHEET](../../CHEATSHEET.md) for API tables.

## What this lesson teaches

```text
 WHAT YOU ALREADY KNOW (Semantic Kernel)
   var kernel = Kernel.CreateBuilder().AddOpenAIChatCompletion(...).Build();
   var agent  = new ChatCompletionAgent { Kernel = kernel, Instructions = ..};
   await foreach (var item in agent.InvokeAsync("hi")) ...

 WHAT CHANGES IN MICROSOFT AGENT FRAMEWORK (MAF)
   • There is NO Kernel. The foundation is Microsoft.Extensions.AI's
     IChatClient (provider neutral: OpenAI, Azure, Ollama, OpenRouter...).
   • chatClient.AsAIAgent(...) turns any IChatClient into an AIAgent.
   • agent.RunAsync(...) returns ONE AgentResponse (Text, Messages, Usage).
   • Settings (temperature, max tokens, tools) live in ChatOptions.

 DEMOS
   1. Create an agent from an IChatClient and run it
   2. ChatClientAgentOptions + per-run option overrides
   3. Inspect the agent object (no model call)
```

Everything is in [Program.cs](./Program.cs) — read the numbered demos top-to-bottom; each one is commented.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 1 (Core Agents)\01-FirstAgent"
```



| | |
|---|---|
| Live model requests (first run) | ~2 |
| Re-runs | free — answers are replayed from `.maf-cache` (set `MAF_NO_CACHE=1` to force fresh calls) |
