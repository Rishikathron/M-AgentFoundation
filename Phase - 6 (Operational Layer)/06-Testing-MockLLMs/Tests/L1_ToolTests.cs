// LEVEL 1 — Test the tools WITHOUT any model.
//
// Tools are ordinary C# methods. Most agent bugs are really tool bugs (bad validation,
// wrong dates, missing "not found" handling), and these tests are fast, free and exact.
// Inject dependencies (repository, TimeProvider) so you can control them.
using Microsoft.Extensions.Time.Testing;

namespace SupportApp.Tests;

public class L1_ToolTests
{
    [Fact]
    public void GetOrderStatus_known_order_returns_status_and_total()
    {
        string result = TestData.Tools().GetOrderStatus("ORD-1001");

        Assert.Equal("ORD-1001: Shipped, total 59.90 USD", result);
    }

    [Theory]
    [InlineData("1001")]
    [InlineData("ORD-1")]
    [InlineData("ORD-1001; DROP TABLE orders")]
    public void GetOrderStatus_rejects_malformed_ids(string badId)
    {
        // The MODEL chooses tool arguments — treat them like untrusted user input.
        Assert.StartsWith("ERROR:", TestData.Tools().GetOrderStatus(badId));
    }

    [Fact]
    public void GetOrderStatus_unknown_order_says_not_found_instead_of_throwing()
    {
        // Returning a clear message lets the model recover ("I couldn't find that order").
        Assert.StartsWith("NOT_FOUND:", TestData.Tools().GetOrderStatus("ORD-9999"));
    }

    [Theory]
    [InlineData(29, "ELIGIBLE")]
    [InlineData(30, "ELIGIBLE")]       // boundary: day 30 is still inside the window
    [InlineData(31, "NOT_ELIGIBLE")]
    public void CheckRefundEligibility_respects_the_30_day_boundary(int ageDays, string expected)
    {
        var order = new Order("ORD-2000", "Delivered", 10m, TestData.Now.AddDays(-ageDays));
        var tools = new OrderTools(new InMemoryOrderRepository(order), new FakeTimeProvider(TestData.Now));

        string result = tools.CheckRefundEligibility("ORD-2000");

        Assert.StartsWith(expected + ":", result);
    }

    [Fact]
    public void FakeTimeProvider_lets_you_move_time_forward()
    {
        var clock = new FakeTimeProvider(TestData.Now);
        var tools = new OrderTools(TestData.Orders(), clock);
        Assert.StartsWith("ELIGIBLE", tools.CheckRefundEligibility("ORD-1001"));     // 3 days old

        clock.Advance(TimeSpan.FromDays(28));                                         // now 31 days old

        Assert.StartsWith("NOT_ELIGIBLE", tools.CheckRefundEligibility("ORD-1001"));
    }
}
