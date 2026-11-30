using Microsoft.Extensions.Time.Testing;

namespace SupportApp.Tests;

/// <summary>Shared test data. A FIXED clock makes date logic deterministic.</summary>
internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

    public static readonly Order Shipped = new("ORD-1001", "Shipped", 59.90m, Now.AddDays(-3));
    public static readonly Order Old     = new("ORD-1002", "Delivered", 120.00m, Now.AddDays(-45));

    public static InMemoryOrderRepository Orders() => new(Shipped, Old);

    public static FakeTimeProvider Clock() => new(Now);

    public static OrderTools Tools() => new(Orders(), Clock());
}
