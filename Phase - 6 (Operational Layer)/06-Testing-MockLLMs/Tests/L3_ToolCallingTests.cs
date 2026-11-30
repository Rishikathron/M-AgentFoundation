// LEVEL 3 — Test the TOOL-CALLING LOOP.
//
// A real model answers in two steps:  (1) "call GetOrderStatus(ORD-1001)"  (2) final text.
// The fake model scripts exactly that, so we can verify the framework plumbing:
//   the tool really ran, its result went back to the model, and the final answer used it.
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace SupportApp.Tests;

public class L3_ToolCallingTests
{
    /// <summary>Step 1: ask for a tool. Step 2: answer using the tool result.</summary>
    private static ScriptedChatClient ModelThatCalls(string tool, string orderId) => new((messages, _) =>
        ScriptedChatClient.LastToolResult(messages) is { } toolResult
            ? ScriptedChatClient.Reply($"Here is what I found: {toolResult.Result}")
            : ScriptedChatClient.CallTool(tool, new Dictionary<string, object?> { ["orderId"] = orderId }));

    [Fact]
    public async Task Tool_runs_and_its_result_is_used_in_the_final_answer()
    {
        var fakeModel = ModelThatCalls(nameof(OrderTools.GetOrderStatus), "ORD-1001");
        OrderTools tools = TestData.Tools();
        AIAgent agent = SupportAgentFactory.Create(fakeModel, tools);

        AgentResponse response = await agent.RunAsync("Where is my order ORD-1001?", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, tools.Invocations[nameof(OrderTools.GetOrderStatus)]);   // tool ran once
        Assert.Equal(2, fakeModel.CallCount);                                     // ask → tool → answer
        Assert.Contains("Shipped", response.Text);
    }

    [Fact]
    public async Task Second_model_request_contains_the_tool_result()
    {
        var fakeModel = ModelThatCalls(nameof(OrderTools.CheckRefundEligibility), "ORD-1002");
        AIAgent agent = SupportAgentFactory.Create(fakeModel, TestData.Tools());

        await agent.RunAsync("Can I refund ORD-1002?", cancellationToken: TestContext.Current.CancellationToken);

        FunctionResultContent? result = ScriptedChatClient.LastToolResult(fakeModel.Requests[1]);
        Assert.NotNull(result);
        Assert.StartsWith("NOT_ELIGIBLE", result.Result?.ToString());
    }

    [Fact]
    public async Task Unknown_tool_name_from_the_model_does_not_crash_the_agent()
    {
        // Models sometimes hallucinate tool names. The framework reports an error back to
        // the model instead of throwing, so the model can recover.
        var fakeModel = ModelThatCalls("DeleteAllOrders", "ORD-1001");
        OrderTools tools = TestData.Tools();
        AIAgent agent = SupportAgentFactory.Create(fakeModel, tools);

        AgentResponse response = await agent.RunAsync("Hi", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(tools.Invocations);
        Assert.Equal(2, fakeModel.CallCount);
        Assert.Contains("not found", response.Text, StringComparison.OrdinalIgnoreCase);
    }
}
