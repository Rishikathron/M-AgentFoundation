// ╔══════════════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 7 · 04 — MICROSOFT FOUNDRY HOSTED AGENTS (managed hosting)                      ║
// ╠══════════════════════════════════════════════════════════════════════════════════════╣
// ║  P7·01-03: YOU host the agent (ASP.NET Core, Redis sessions, Docker, nginx, scaling). ║
// ║  Foundry Hosted Agents: you ship the SAME agent code as a container; Foundry runs it  ║
// ║  and owns endpoint, Entra identity, scaling (to zero), session storage, telemetry.   ║
// ║                                                                                      ║
// ║  The contract between your container and Foundry is a small HTTP protocol:           ║
// ║      POST /responses (OpenAI Responses API shape)  +  GET /readiness  on port 8088    ║
// ║  Microsoft.Agents.AI.Foundry.Hosting implements it in two lines:                     ║
// ║      builder.Services.AddFoundryResponses(agent);   app.MapFoundryResponses();       ║
// ║                                                                                      ║
// ║  Because the contract is plain HTTP, this lesson runs it LOCALLY with no Azure:      ║
// ║  exactly what `azd ai agent run` does on your machine before `azd deploy`.           ║
// ║                                                                                      ║
// ║  Demos (easy → production):                                                          ║
// ║    1. Host an agent with the Foundry contract and call POST /responses with raw JSON  ║
// ║    2. Call it like a model: OpenAI SDK + a MAF agent on top (multi-turn)              ║
// ║    3. Streaming: the Responses SSE event sequence                                    ║
// ║    4. Tools execute INSIDE the hosted container (client only sees the answer)        ║
// ║    5. Sessions survive a sandbox restart (scale-to-zero) via a session store          ║
// ║    6. Same code, three environments: fake → OpenRouter → Foundry (config only)       ║
// ║                                                                                      ║
// ║  Modes:  (default) random port, run demos, stop. Fake model, offline.                ║
// ║          --live    use the real OpenRouter model                                     ║
// ║          --serve   keep running on http://localhost:8088 (like the Foundry container) ║
// ╚══════════════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Azure.AI.Projects;
using Azure.Identity;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Foundry.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.AI;
using OpenAI;

bool live = args.Contains("--live");
bool serve = args.Contains("--serve");

if (serve)
{
    // Exactly what runs inside the Foundry container (port 8088 is the Foundry default).
    var host = await FoundryHost.StartAsync(AgentFactory.Create(live), FileSystemAgentSessionStore.CreateDefault(), "http://localhost:8088");
    Ui.Info($"Foundry-compatible agent listening on {host.Url}  (POST /responses, GET /readiness). Ctrl+C to stop.");
    Ui.Info("Try:  azd ai agent invoke --local \"Hello!\"   or use requests.http");
    await host.App.WaitForShutdownAsync();
    return;
}

Ui.Title("Phase 7 · 04 — Microsoft Foundry Hosted Agents (run locally)");
await Ui.RunDemosAsync(
    ("Demo 1: The Foundry contract — POST /responses with raw JSON", RawContractAsync),
    ("Demo 2: Call the hosted agent like a model (OpenAI SDK + MAF agent)", SdkClientAsync),
    ("Demo 3: Streaming — the Responses SSE event sequence", StreamingAsync),
    ("Demo 4: Tools run inside the hosted container", ToolsAsync),
    ("Demo 5: Sessions survive a sandbox restart (scale to zero)", SandboxRestartAsync),
    ("Demo 6: Same code, three environments (config only)", EnvironmentsAsync));

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEMO 1 — the HTTP contract. Nothing MAF-specific on the client: just JSON over HTTP.
// ═══════════════════════════════════════════════════════════════════════════════════════
async Task RawContractAsync()
{
    await using var host = await FoundryHost.StartAsync(AgentFactory.Create(live), new InMemoryAgentSessionStore());

    Ui.Info("Endpoints added by MapFoundryResponses():");
    foreach (string route in host.Routes) Ui.Info($"   {route}");

    var ready = await host.Http.GetAsync("/readiness");
    Ui.Info($"GET /readiness → {(int)ready.StatusCode} (Foundry polls this before sending traffic)");

    Ui.User("Give me one tip for testing hosted agents.");
    var response = await host.Http.PostAsJsonAsync("/responses", new { input = "Give me one tip for testing hosted agents.", stream = false });
    JsonElement json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    Ui.Agent("assistant", ResponseJson.Text(json));
    Ui.Info($"status           = {json.GetProperty("status")}");
    Ui.Info($"id               = {json.GetProperty("id")}       ← pass as previous_response_id to continue");
    Ui.Info($"agent_session_id = {json.GetProperty("agent_session_id").GetString()![..16]}…  ← identifies the sandbox session");
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEMO 2 — because it speaks the Responses API, ANY OpenAI client can call it,
//  and a MAF agent can wrap it (same "remote agent" idea as P7·01 / P5 A2A).
// ═══════════════════════════════════════════════════════════════════════════════════════
async Task SdkClientAsync()
{
    await using var host = await FoundryHost.StartAsync(AgentFactory.Create(live), new InMemoryAgentSessionStore());

    // (a) Plain OpenAI SDK — the API key is ignored locally; in Foundry you use an Entra ID token.
    var openAI = new OpenAIClient(new System.ClientModel.ApiKeyCredential("local"), new OpenAIClientOptions { Endpoint = new Uri(host.Url) });
    IChatClient remote = openAI.GetResponsesClient().AsIChatClient("assistant");

    ChatResponse first = await remote.GetResponseAsync("Hi! My name is Asha.");
    Ui.User("Hi! My name is Asha.");
    Ui.Agent("assistant", first.Text);

    // (b) Multi-turn: pass the previous response id (the SDK maps ConversationId → previous_response_id).
    ChatResponse second = await remote.GetResponseAsync("What is my name?", new ChatOptions { ConversationId = first.ConversationId });
    Ui.User("What is my name?");
    Ui.Agent("assistant", second.Text);

    // (c) A MAF agent on top: the session does the response-id threading for you.
    AIAgent client = new ChatClientAgent(remote, new ChatClientAgentOptions { Name = "remote-assistant", UseProvidedChatClientAsIs = true });
    AgentSession session = await client.CreateSessionAsync();
    foreach (string q in new[] { "My name is Ravi.", "What is my name?" })
    {
        Ui.User(q);
        Ui.Agent("remote-assistant", (await client.RunAsync(q, session)).Text);
    }
    Ui.Info("History lives on the SERVER (response chain); the client only keeps the last response id.");
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEMO 3 — streaming. "stream": true returns standard Responses server-sent events.
// ═══════════════════════════════════════════════════════════════════════════════════════
async Task StreamingAsync()
{
    await using var host = await FoundryHost.StartAsync(AgentFactory.Create(live), new InMemoryAgentSessionStore());

    // (a) Raw SSE: see the event names any Responses client understands.
    var request = new HttpRequestMessage(HttpMethod.Post, "/responses") { Content = JsonContent.Create(new { input = "Tell me about hosted agents", stream = true }) };
    using var raw = await host.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
    var events = new List<string>();
    using (var reader = new StreamReader(await raw.Content.ReadAsStreamAsync()))
        while (await reader.ReadLineAsync() is { } line)
            if (line.StartsWith("event: ") && (events.Count == 0 || events[^1] != line[7..])) events.Add(line[7..]);
    Ui.Info("SSE events: " + string.Join(" → ", events));

    // (b) The same stream through MAF: tokens arrive as AgentResponseUpdates.
    var openAI = new OpenAIClient(new System.ClientModel.ApiKeyCredential("local"), new OpenAIClientOptions { Endpoint = new Uri(host.Url) });
    AIAgent client = new ChatClientAgent(openAI.GetResponsesClient().AsIChatClient("assistant"), new ChatClientAgentOptions { UseProvidedChatClientAsIs = true });
    Ui.User("Tell me about hosted agents");
    Console.Write("   assistant (streaming): ");
    await foreach (AgentResponseUpdate update in client.RunStreamingAsync("Tell me about hosted agents")) Console.Write(update.Text);
    Console.WriteLine();
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEMO 4 — tools are part of YOUR code, so they execute inside the container.
//  The caller never sees (or needs credentials for) your order database.
// ═══════════════════════════════════════════════════════════════════════════════════════
async Task ToolsAsync()
{
    OrderTools.Calls = 0;
    await using var host = await FoundryHost.StartAsync(AgentFactory.Create(live), new InMemoryAgentSessionStore());

    Ui.User("Where is order 1042?");
    var response = await host.Http.PostAsJsonAsync("/responses", new { input = "Where is order 1042?" });
    JsonElement json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    Ui.Agent("assistant", ResponseJson.Text(json));

    Ui.Info($"GetOrderStatus executed {OrderTools.Calls} time(s) inside the host.");
    Ui.Info($"Output items returned to the client: {string.Join(", ", json.GetProperty("output").EnumerateArray().Select(i => i.GetProperty("type").GetString()))}");
    Ui.Info("In Foundry, shared tools can also come from a Foundry Toolbox (MCP) via AddFoundryToolboxes(...).");
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEMO 5 — Foundry scales idle sandboxes to zero. Anything you keep in memory is gone,
//  but $HOME is persistent, so FileSystemAgentSessionStore (session state on disk) survives.
//  We simulate it: host A handles turn 1, is STOPPED, host B starts on the same "disk".
//
//  Two ids, two jobs:
//    previous_response_id → WHICH CONVERSATION (selects the AgentSession to load)
//    agent_session_id     → WHICH SANDBOX (routes the request to the same $HOME volume)
// ═══════════════════════════════════════════════════════════════════════════════════════
async Task SandboxRestartAsync()
{
    string home = Path.Combine(Path.GetTempPath(), "maf-p7-04-home", Guid.NewGuid().ToString("N")[..8]);
    string sandboxId, lastResponseId;

    await using (var sandboxA = await FoundryHost.StartAsync(AgentFactory.Create(live), new FileSystemAgentSessionStore(home)))
    {
        Ui.User("Hi, my name is Asha and I prefer short answers.");
        var r = await sandboxA.Http.PostAsJsonAsync("/responses", new { input = "Hi, my name is Asha and I prefer short answers." });
        JsonElement json = JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;
        Ui.Agent("assistant", ResponseJson.Text(json));
        sandboxId = json.GetProperty("agent_session_id").GetString()!;
        lastResponseId = json.GetProperty("id").GetString()!;
    }
    Ui.Warn("Sandbox A stopped (idle → scaled to zero). In-memory state is gone.");
    foreach (string file in Directory.GetFiles(home, "*.json", SearchOption.AllDirectories))
        Ui.Info($"On the persistent volume: {Path.GetFileName(file)[..12]}….json = {File.ReadAllText(file)}");

    await using (var sandboxB = await FoundryHost.StartAsync(AgentFactory.Create(live), new FileSystemAgentSessionStore(home)))
    {
        Ui.Info("Sandbox B started on the same volume. The client continues the conversation:");
        Ui.User("What's my name?");
        var r = await sandboxB.Http.PostAsJsonAsync("/responses", new { input = "What's my name?", previous_response_id = lastResponseId, agent_session_id = sandboxId });
        Ui.Agent("assistant", ResponseJson.Text(JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement));

        Ui.Info("A NEW conversation (no previous_response_id) gets a fresh session:");
        Ui.User("What's my name?");
        r = await sandboxB.Http.PostAsJsonAsync("/responses", new { input = "What's my name?", agent_session_id = sandboxId });
        Ui.Agent("assistant", ResponseJson.Text(JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement));
    }
    Ui.Info("UserProfileMemory wrote the name to session.StateBag → the store saved it to disk → sandbox B reloaded it.");
    Directory.Delete(home, recursive: true);
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEMO 6 — the hosting code never changes; only the IChatClient/agent source does.
// ═══════════════════════════════════════════════════════════════════════════════════════
Task EnvironmentsAsync()
{
    Ui.Info("AgentFactory.Create() picks the model from configuration:");
    Ui.Info("   FOUNDRY_PROJECT_ENDPOINT set  → AIProjectClient + DefaultAzureCredential (Entra ID, no keys)");
    Ui.Info("   --live                        → OpenRouter via AIClients.CreateChatClient()");
    Ui.Info("   otherwise                     → offline fake model (this run)");
    Ui.Info($"Selected now: {AgentFactory.Describe(live)}");
    Ui.Info("Foundry injects FOUNDRY_PROJECT_ENDPOINT, AZURE_AI_MODEL_DEPLOYMENT_NAME and");
    Ui.Info("APPLICATIONINSIGHTS_CONNECTION_STRING into the container at runtime.");
    Ui.Info("Deploy:  azd ext install azure.ai.agents → azd ai agent init → azd ai agent run → azd deploy");
    return Task.CompletedTask;
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  HOST — this is ALL the Foundry-specific server code you write.
// ═══════════════════════════════════════════════════════════════════════════════════════
sealed class FoundryHost : IAsyncDisposable
{
    public required WebApplication App { get; init; }
    public required string Url { get; init; }
    public required HttpClient Http { get; init; }
    public IEnumerable<string> Routes => App.Services.GetRequiredService<EndpointDataSource>().Endpoints
        .OfType<RouteEndpoint>()
        .Select(e => $"{e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.FirstOrDefault() ?? "GET",-6} /{e.RoutePattern.RawText?.TrimStart('/')}");

    public static async Task<FoundryHost> StartAsync(AIAgent agent, AgentSessionStore sessionStore, string url = "http://127.0.0.1:0")
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls(url);
        builder.Logging.SetMinimumLevel(LogLevel.Error);

        builder.Services.AddFoundryResponses(agent, sessionStore);   // ← 1 of 2

        WebApplication app = builder.Build();
        app.MapFoundryResponses();                                   // ← 2 of 2
        await app.StartAsync();

        string address = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/');
        return new FoundryHost { App = app, Url = address, Http = new HttpClient { BaseAddress = new Uri(address) } };
    }

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        await App.StopAsync();
        await App.DisposeAsync();
    }
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  THE AGENT — identical to any other lesson. Hosting doesn't change how you build it.
// ═══════════════════════════════════════════════════════════════════════════════════════
static class AgentFactory
{
    const string Instructions = "You are Contoso's assistant. Use GetOrderStatus for order questions. Be brief.";

    public static string Describe(bool live) =>
        Environment.GetEnvironmentVariable("FOUNDRY_PROJECT_ENDPOINT") is { Length: > 0 } ? "Foundry project model"
        : live ? "OpenRouter (live)" : "offline fake model";

    public static AIAgent Create(bool live)
    {
        var options = new ChatClientAgentOptions
        {
            Name = "assistant",
            ChatOptions = new ChatOptions { Instructions = Instructions, Tools = [AIFunctionFactory.Create(OrderTools.GetOrderStatus)] },
            AIContextProviders = [new UserProfileMemory()],
        };

        // In Foundry: identity-based auth, model deployment injected by the platform.
        if (Environment.GetEnvironmentVariable("FOUNDRY_PROJECT_ENDPOINT") is { Length: > 0 } endpoint)
        {
            options.ChatOptions.ModelId = Environment.GetEnvironmentVariable("AZURE_AI_MODEL_DEPLOYMENT_NAME") ?? "gpt-4.1";
            return new AIProjectClient(new Uri(endpoint), new DefaultAzureCredential()).AsAIAgent(options);
        }

        IChatClient chat = live ? AIClients.CreateChatClient() : FakeModel.Create();
        return chat.AsAIAgent(options);
    }
}

public static class OrderTools
{
    public static int Calls;

    [Description("Gets the shipping status of an order.")]
    public static string GetOrderStatus([Description("The order number")] string orderId)
    {
        Interlocked.Increment(ref Calls);
        return orderId == "1042" ? "Shipped on Monday, arriving Thursday." : "Order not found.";
    }
}

/// <summary>Remembers the user's name in the SESSION (not in the chat history), so it is
/// persisted by whatever AgentSessionStore the host uses.</summary>
sealed class UserProfileMemory : AIContextProvider
{
    const string Key = "user-profile";

    protected override ValueTask<AIContext> ProvideAIContextAsync(InvokingContext context, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(context.Session is not null && context.Session.StateBag.TryGetValue(Key, out UserProfile? p) && p is not null
            ? new AIContext { Instructions = $"The user's name is {p.Name}." }
            : new AIContext());

    protected override ValueTask StoreAIContextAsync(InvokedContext context, CancellationToken cancellationToken = default)
    {
        string text = string.Join(" ", context.RequestMessages.Where(m => m.Role == ChatRole.User).Select(m => m.Text));
        if (context.Session is not null && Regex.Match(text, @"my name is (\w+)", RegexOptions.IgnoreCase) is { Success: true } m)
            context.Session.StateBag.SetValue(Key, new UserProfile(m.Groups[1].Value));
        return ValueTask.CompletedTask;
    }
}

public sealed record UserProfile(string Name);

static class ResponseJson
{
    /// <summary>Concatenates all output_text parts of the assistant message(s).</summary>
    public static string Text(JsonElement response) => string.Concat(
        response.GetProperty("output").EnumerateArray()
            .Where(i => i.GetProperty("type").GetString() == "message")
            .SelectMany(i => i.GetProperty("content").EnumerateArray())
            .Where(c => c.GetProperty("type").GetString() == "output_text")
            .Select(c => c.GetProperty("text").GetString()));
}

/// <summary>Offline stand-in for the LLM so the lesson runs without keys or quota.</summary>
static class FakeModel
{
    public static IChatClient Create() => new ScriptedChatClient((messages, options) =>
    {
        if (ScriptedChatClient.LastToolResult(messages) is { } result)
            return ScriptedChatClient.Reply($"Order 1042: {result.Result}");

        string user = ScriptedChatClient.LastUserText(messages);
        string instructions = options?.Instructions ?? "";
        Match known = Regex.Match(instructions, @"The user's name is (\w+)");
        Match told = messages.Where(m => m.Role == ChatRole.User).Select(m => Regex.Match(m.Text, @"my name is (\w+)", RegexOptions.IgnoreCase)).LastOrDefault(x => x.Success) ?? Match.Empty;

        if (Regex.Match(user, @"order (\d+)", RegexOptions.IgnoreCase) is { Success: true } order)
            return ScriptedChatClient.CallTool("GetOrderStatus", new Dictionary<string, object?> { ["orderId"] = order.Groups[1].Value });
        if (user.Contains("my name?", StringComparison.OrdinalIgnoreCase))
            return ScriptedChatClient.Reply(known.Success ? $"Your name is {known.Groups[1].Value} (from session memory)."
                : told.Success ? $"Your name is {told.Groups[1].Value} (from the conversation history)."
                : "I don't know your name yet.");
        if (told.Success && user.Contains("my name is", StringComparison.OrdinalIgnoreCase))
            return ScriptedChatClient.Reply($"Nice to meet you, {told.Groups[1].Value}!");
        if (user.Contains("tip", StringComparison.OrdinalIgnoreCase))
            return ScriptedChatClient.Reply("Run the container locally and hit /responses before deploying.");
        return ScriptedChatClient.Reply("Hosted agents are your own agent code running as a container that Foundry manages for you.");
    });
}


