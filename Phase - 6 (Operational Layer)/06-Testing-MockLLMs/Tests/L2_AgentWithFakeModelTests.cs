// LEVEL 2 — Test the agent with a FAKE model (ScriptedChatClient).
//
// ChatClientAgent only talks to IChatClient, so we plug in a fake that:
//   • returns whatever we script  → deterministic assertions on the agent's reply
//   • records every request       → assert WHAT the agent sent to the model
//                                    (instructions, user text, advertised tools)
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace SupportApp.Tests;

public class L2_AgentWithFakeModelTests
{
    [Fact]
    public async Task Agent_returns_the_model_text()
    {
        var fakeModel = new ScriptedChatClient((_, _) => ScriptedChatClient.Reply("Hello from the fake model!"));
        AIAgent agent = SupportAgentFactory.Create(fakeModel, TestData.Tools());

        AgentResponse response = await agent.RunAsync("Hi", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("Hello from the fake model!", response.Text);
        Assert.Equal(1, fakeModel.CallCount);
    }

    [Fact]
    public async Task Agent_sends_user_text_instructions_and_tools_to_the_model()
    {
        ChatOptions? seenOptions = null;
        var fakeModel = new ScriptedChatClient((_, options) =>
        {
            seenOptions = options;
            return ScriptedChatClient.Reply("ok");
        });
        AIAgent agent = SupportAgentFactory.Create(fakeModel, TestData.Tools());

        await agent.RunAsync("Where is ORD-1001?", cancellationToken: TestContext.Current.CancellationToken);

        IReadOnlyList<ChatMessage> request = Assert.Single(fakeModel.Requests);
        Assert.Equal("Where is ORD-1001?", ScriptedChatClient.LastUserText(request));

        // Instructions reach the model either as ChatOptions.Instructions or as a system message.
        string allPromptText = (seenOptions?.Instructions ?? "") + string.Join("\n", request.Where(m => m.Role == ChatRole.System).Select(m => m.Text));
        Assert.Contains("Contoso customer support", allPromptText);

        string[] toolNames = [.. (seenOptions?.Tools ?? []).Select(t => t.Name)];
        Assert.Contains(nameof(OrderTools.GetOrderStatus), toolNames);
        Assert.Contains(nameof(OrderTools.CheckRefundEligibility), toolNames);
    }

    [Fact]
    public async Task Usage_from_the_model_is_reported_on_the_agent_response()
    {
        // Token usage drives cost tracking (Phase 6 · 08) — make sure it flows through.
        var fakeModel = new ScriptedChatClient((_, _) => ScriptedChatClient.Reply("ok", inputTokens: 120, outputTokens: 7));
        AIAgent agent = SupportAgentFactory.Create(fakeModel, TestData.Tools());

        AgentResponse response = await agent.RunAsync("Hi", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(120, response.Usage?.InputTokenCount);
        Assert.Equal(7, response.Usage?.OutputTokenCount);
    }
}
