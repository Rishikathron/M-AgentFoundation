// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 1 · 01 — YOUR FIRST AGENT                                               ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    var kernel = Kernel.CreateBuilder().AddOpenAIChatCompletion(...).Build();   ║
// ║    var agent  = new ChatCompletionAgent { Kernel = kernel, Instructions = ..}; ║
// ║    await foreach (var item in agent.InvokeAsync("hi")) ...                     ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MICROSOFT AGENT FRAMEWORK (MAF)                               ║
// ║    • There is NO Kernel. The foundation is Microsoft.Extensions.AI's           ║
// ║      IChatClient (provider neutral: OpenAI, Azure, Ollama, OpenRouter...).     ║
// ║    • chatClient.AsAIAgent(...) turns any IChatClient into an AIAgent.          ║
// ║    • agent.RunAsync(...) returns ONE AgentResponse (Text, Messages, Usage).    ║
// ║    • Settings (temperature, max tokens, tools) live in ChatOptions.            ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Create an agent from an IChatClient and run it                          ║
// ║    2. ChatClientAgentOptions + per-run option overrides                       ║
// ║    3. Inspect the agent object (no model call)                                ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 1 · 01 — Your first agent");

// One IChatClient for the whole lesson (OpenRouter via the OpenAI SDK — see Shared/AIClients.cs).
IChatClient chatClient = AIClients.CreateChatClient();

await Ui.RunDemosAsync(
    ("Demo 1: Create an agent and run it", CreateAndRunAsync),
    ("Demo 2: Agent options and per-run overrides", OptionsAsync),
    ("Demo 3: Inspect the agent (no model call)", InspectAsync));

async Task CreateAndRunAsync()
{
    // The simplest possible agent: a name + instructions (= SK's ChatCompletionAgent.Instructions).
    AIAgent agent = chatClient.AsAIAgent(
        name: "Helper",
        instructions: "You are a concise assistant. Answer in at most two sentences.");

    const string question = "What is an AI agent? Answer in one sentence.";
    Ui.User(question);

    // RunAsync = one complete agent run. With tools, it would loop (call tool → call model) until done.
    AgentResponse response = await agent.RunAsync(question);

    Ui.Agent(agent.Name!, response.Text);
    Ui.Info($"Messages returned: {response.Messages.Count} | " +
            $"tokens in/out: {response.Usage?.InputTokenCount}/{response.Usage?.OutputTokenCount}");
}

async Task OptionsAsync()
{
    // ChatClientAgentOptions is the "full" constructor. Model settings go into ChatOptions —
    // the same type you would use with a raw IChatClient (in SK this was PromptExecutionSettings).
    AIAgent poet = chatClient.AsAIAgent(new ChatClientAgentOptions
    {
        Name = "Poet",
        Description = "Writes very short poems.",
        ChatOptions = new ChatOptions
        {
            Instructions = "Write a haiku (3 lines) about the topic you are given. Output only the haiku.",
            Temperature = 0.9f,
            // MaxOutputTokens = 1000,
            // ↑ Careful with output limits on "reasoning" models: hidden thinking tokens count against
            //   the limit. With this model even 1000 tokens were all spent on reasoning → EMPTY answer
            //   (FinishReason = Length). Leave it unset or make it generous.
        },
    });

    // Per-run override: this single run uses a low temperature without changing the agent.
    var runOptions = new ChatClientAgentRunOptions(new ChatOptions { Temperature = 0.2f });

    Ui.User("Topic: .NET developers learning agents");
    AgentResponse response = await poet.RunAsync("Topic: .NET developers learning agents", session: null, options: runOptions);
    Ui.Agent(poet.Name!, Environment.NewLine + response.Text.Trim());
    Ui.Info($"Finish reason: {response.FinishReason} | reasoning tokens: {response.Usage?.ReasoningTokenCount}");
    if (string.IsNullOrWhiteSpace(response.Text))
        throw new InvalidOperationException("Empty answer — check FinishReason / MaxOutputTokens.");
}

Task InspectAsync()
{
    AIAgent agent = chatClient.AsAIAgent(name: "Inspector", instructions: "Be helpful.", description: "Demo agent");

    // Every agent has a stable Id, an optional Name and Description (used later for multi-agent routing).
    Ui.Info($"Type        : {agent.GetType().Name}");
    Ui.Info($"Id          : {agent.Id}");
    Ui.Info($"Name        : {agent.Name}");
    Ui.Info($"Description : {agent.Description}");

    // GetService lets you reach the underlying pieces (like kernel.GetRequiredService<T>() in SK).
    var metadata = agent.GetService<ChatClientMetadata>();
    Ui.Info($"Provider    : {metadata?.ProviderName} | model: {metadata?.DefaultModelId}");
    return Task.CompletedTask;
}
