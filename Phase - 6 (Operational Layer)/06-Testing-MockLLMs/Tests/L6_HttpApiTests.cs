// LEVEL 6 — INTEGRATION test of the HTTP API with an in-memory server (TestServer).
//
// The full ASP.NET Core pipeline runs (routing, JSON, DI, the agent, its middleware, tools)
// — only the LLM is fake. No ports, no network, runs in milliseconds.
using System.Net;
using System.Net.Http.Json;
using MafLearning.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;

namespace SupportApp.Tests;

public sealed class L6_HttpApiTests : IAsyncLifetime
{
    private readonly ScriptedChatClient _fakeModel = new((messages, _) =>
        ScriptedChatClient.LastToolResult(messages) is { } r
            ? ScriptedChatClient.Reply($"Status: {r.Result}")
            : ScriptedChatClient.LastUserText(messages).Contains("ORD-")
                ? ScriptedChatClient.CallTool(nameof(OrderTools.GetOrderStatus), new Dictionary<string, object?> { ["orderId"] = "ORD-1001" })
                : ScriptedChatClient.Reply($"You said: {ScriptedChatClient.LastUserText(messages)}"));

    private WebApplication _app = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();                                    // in-memory server
        builder.Services.AddSupportApp(_fakeModel, TestData.Orders(), TestData.Clock());   // fake model injected here

        _app = builder.Build();
        _app.MapSupportApi();
        await _app.StartAsync();
        _http = _app.GetTestClient();
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task Health_endpoint_is_ok()
    {
        HttpResponseMessage response = await _http.GetAsync("/health", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Chat_endpoint_runs_the_agent_and_its_tools()
    {
        HttpResponseMessage response = await _http.PostAsJsonAsync("/api/chat", new ChatRequest("Where is ORD-1001?", null), TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
        ChatReply? reply = await response.Content.ReadFromJsonAsync<ChatReply>(TestContext.Current.CancellationToken);
        Assert.Contains("Shipped", reply!.Reply);
        Assert.False(string.IsNullOrEmpty(reply.SessionId));
    }

    [Fact]
    public async Task Empty_message_is_rejected_with_400_and_costs_nothing()
    {
        HttpResponseMessage response = await _http.PostAsJsonAsync("/api/chat", new ChatRequest("  ", null), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, _fakeModel.CallCount);
    }

    [Fact]
    public async Task Unknown_session_id_returns_404()
    {
        HttpResponseMessage response = await _http.PostAsJsonAsync("/api/chat", new ChatRequest("hi", "does-not-exist"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Same_session_id_continues_the_conversation()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        ChatReply? first = await (await _http.PostAsJsonAsync("/api/chat", new ChatRequest("My name is Asha.", null), ct)).Content.ReadFromJsonAsync<ChatReply>(ct);
        await _http.PostAsJsonAsync("/api/chat", new ChatRequest("What is my name?", first!.SessionId), ct);

        Assert.Contains(_fakeModel.Requests[^1], m => m.Text == "My name is Asha.");
    }
}
