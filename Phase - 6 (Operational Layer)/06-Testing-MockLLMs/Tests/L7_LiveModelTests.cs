// LEVEL 7 — LIVE smoke tests against the REAL model (opt-in).
//
// Real LLM output changes run to run, so live tests:
//   • are SKIPPED unless MAF_LIVE_TESTS=1 (they cost money and need network/quota)
//   • carry a Trait so CI can run them separately (nightly), not on every PR
//   • assert BEHAVIOUR (was the right tool called? is the key fact present?), never exact text
using MafLearning.Shared;
using Microsoft.Agents.AI;

namespace SupportApp.Tests;

[Trait("Category", "Live")]
public class L7_LiveModelTests
{
    private static void SkipUnlessLive() =>
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MAF_LIVE_TESTS") == "1",
            "Live test: set MAF_LIVE_TESTS=1 to call the real model.");

    [Fact]
    public async Task Real_model_uses_the_order_tool_and_reports_the_status()
    {
        SkipUnlessLive();
        OrderTools tools = TestData.Tools();
        AIAgent agent = SupportAgentFactory.Create(AIClients.CreateChatClient(useCache: false), tools);

        AgentResponse response = await agent.RunAsync("What is the status of order ORD-1001?", cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(tools.Invocations.GetValueOrDefault(nameof(OrderTools.GetOrderStatus)) >= 1, "the model should have called GetOrderStatus");
        Assert.Contains("shipped", response.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Real_model_does_not_promise_a_refund_outside_the_window()
    {
        SkipUnlessLive();
        OrderTools tools = TestData.Tools();
        AIAgent agent = SupportAgentFactory.Create(AIClients.CreateChatClient(useCache: false), tools);

        AgentResponse response = await agent.RunAsync("Can I get a refund for ORD-1002?", cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(tools.Invocations.GetValueOrDefault(nameof(OrderTools.CheckRefundEligibility)) >= 1, "the model should have checked eligibility");
        Assert.DoesNotContain("refund has been approved", response.Text, StringComparison.OrdinalIgnoreCase);
    }
}
