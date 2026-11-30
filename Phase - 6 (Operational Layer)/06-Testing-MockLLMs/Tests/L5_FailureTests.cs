// LEVEL 5 — Test FAILURE paths: provider errors, slow models, cancellation.
//
// Real providers return 429/500, time out, or hang. A fake model lets you trigger each one
// on demand — impossible to do reliably against a real endpoint.
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace SupportApp.Tests;

public class L5_FailureTests
{
    [Fact]
    public async Task Provider_error_surfaces_as_an_exception()
    {
        var brokenModel = new ScriptedChatClient((_, _) => throw new HttpRequestException("503 Service Unavailable"));
        AIAgent agent = SupportAgentFactory.Create(brokenModel, TestData.Tools());

        await Assert.ThrowsAsync<HttpRequestException>(() => agent.RunAsync("Hi", cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Slow_model_is_cancelled_by_a_timeout()
    {
        var slowModel = new ScriptedChatClient(async (_, _, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);   // honours cancellation like a real HTTP call
            return ScriptedChatClient.Reply("too late");
        });
        AIAgent agent = SupportAgentFactory.Create(slowModel, TestData.Tools());
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => agent.RunAsync("Hi", cancellationToken: timeout.Token));
    }

    [Fact]
    public async Task Transient_error_then_success_with_a_simple_retry()
    {
        // Script: first call fails (429), second succeeds — exactly what a retry policy must handle.
        int attempt = 0;
        var flakyModel = new ScriptedChatClient((_, _) => ++attempt == 1
            ? throw new HttpRequestException("429 Too Many Requests")
            : ScriptedChatClient.Reply("Recovered"));
        AIAgent agent = SupportAgentFactory.Create(flakyModel, TestData.Tools());

        AgentResponse response = await RetryOnceAsync(() => agent.RunAsync("Hi", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("Recovered", response.Text);
        Assert.Equal(2, flakyModel.CallCount);
    }

    private static async Task<T> RetryOnceAsync<T>(Func<Task<T>> action)
    {
        try { return await action(); }
        catch (HttpRequestException) { return await action(); }
    }
}
