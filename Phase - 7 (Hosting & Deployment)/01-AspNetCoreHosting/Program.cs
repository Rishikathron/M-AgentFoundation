// ╔══════════════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 7 · 01 — HOSTING AGENTS IN ASP.NET CORE (self-hosted agents)                    ║
// ╠══════════════════════════════════════════════════════════════════════════════════════╣
// ║  Until now every agent lived inside a console app. Real users and other services     ║
// ║  reach agents over HTTP, so the agent becomes a WEB SERVICE.                         ║
// ║                                                                                      ║
// ║  SK:   you registered Kernel + plugins in DI and wrote controllers yourself.         ║
// ║  MAF:  builder.AddAIAgent("name", instructions).WithAITool(...) registers a KEYED    ║
// ║        AIAgent in DI, and Hosting.OpenAI can expose it with standard OpenAI           ║
// ║        endpoints (Responses / Chat Completions) in one line.                         ║
// ║                                                                                      ║
// ║  Demos (easy → production):                                                          ║
// ║    1. Register agents with DI and resolve them by name                               ║
// ║    2. Your own REST endpoint: POST /agents/{name}/chat                                ║
// ║    3. Conversations over HTTP: serialize the session between requests               ║
// ║    4. Streaming tokens with Server-Sent Events (SSE)                                 ║
// ║    5. Standard OpenAI-compatible endpoints: any OpenAI SDK (or MAF) can call you    ║
// ║    6. Production basics: API key auth, health/readiness probes, request timeouts    ║
// ║                                                                                      ║
// ║  Modes:  (default) start on a random port, run the demos, stop. Fake model, offline. ║
// ║          --live    use the real model                                                 ║
// ║          --serve   keep running on http://127.0.0.1:5300 (use requests.http)         ║
// ╚══════════════════════════════════════════════════════════════════════════════════════╝
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Net.Http.Json;
using System.Text.Json;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenAI;

bool live = args.Contains("--live");
bool serve = args.Contains("--serve");
const string ApiKey = "dev-key-123";   // demo only: real apps use Entra ID / JWT (Phase 2 · 06) and Key Vault

// ═══════════════════════════════════════════════════════════════════════════════════════
//  BUILD THE AGENT SERVICE
// ═══════════════════════════════════════════════════════════════════════════════════════
WebApplicationBuilder builder = WebApplication.CreateBuilder();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.UseUrls(serve ? "http://127.0.0.1:5300" : "http://127.0.0.1:0");

// (1) The model is just another DI service. Swap fake ↔ real here, nowhere else.
builder.Services.AddChatClient(live ? AIClients.CreateChatClient() : new WordStreamingChatClient(DemoModel.Create()));

// (2) Register agents BY NAME. Without a chatClient argument, AddAIAgent uses the IChatClient from DI.
IHostedAgentBuilder support = builder
    .AddAIAgent("support", "You are Contoso support. Use GetOrderStatus for order questions. Be brief.")
    .WithAITool(AIFunctionFactory.Create(OrderTools.GetOrderStatus));

// The factory overload gives full control (custom options, middleware, other services from DI).
builder.AddAIAgent("translator", (sp, name) =>
    sp.GetRequiredService<IChatClient>().AsAIAgent(name: name, instructions: "Translate the user's text to French. Reply with the translation only."));

// (5) Services needed by the OpenAI-compatible endpoints.
builder.AddOpenAIResponses();
builder.AddOpenAIChatCompletions();

// (6) Production basics.
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"])
    .AddCheck<ModelConfiguredCheck>("model", tags: ["ready"]);
builder.Services.AddRequestTimeouts(o => o.AddPolicy("agent", TimeSpan.FromSeconds(60)));
builder.Services.AddProblemDetails();
builder.Services.AddSingleton<ConcurrentDictionary<string, string>>();   // session JSON store (Redis in lesson 02)

WebApplication app = builder.Build();

app.UseExceptionHandler();
app.UseRequestTimeouts();
app.Use(async (context, next) =>                                         // (6) API-key check for agent routes
{
    bool isProtected = context.Request.Path.StartsWithSegments("/agents") || context.Request.Path.StartsWithSegments("/support");
    if (isProtected && context.Request.Headers["X-Api-Key"] != ApiKey && context.Request.Headers.Authorization != $"Bearer {ApiKey}")
    {
        await Results.Problem(title: "Missing or invalid API key", statusCode: 401).ExecuteAsync(context);
        return;
    }
    await next(context);
});

// (2) + (3) Custom REST endpoint. Agents are KEYED services: [FromKeyedServices] or IServiceProvider.
app.MapPost("/agents/{name}/chat", async (string name, ChatRequest request, IServiceProvider services,
                                          ConcurrentDictionary<string, string> sessionStore, CancellationToken ct) =>
{
    if (services.GetKeyedService<AIAgent>(name) is not { } agent)
        return Results.Problem(title: $"No agent named '{name}'", statusCode: 404);
    if (string.IsNullOrWhiteSpace(request.Message))
        return Results.Problem(title: "message is required", statusCode: 400);

    // Load the conversation (or start one), run, save. The server keeps NO objects between requests.
    string conversationId = request.ConversationId ?? Guid.NewGuid().ToString("N");
    AgentSession session = sessionStore.TryGetValue($"{name}:{conversationId}", out string? json)
        ? await agent.DeserializeSessionAsync(JsonDocument.Parse(json).RootElement, cancellationToken: ct)
        : await agent.CreateSessionAsync(ct);

    AgentResponse response = await agent.RunAsync(request.Message, session, cancellationToken: ct);

    sessionStore[$"{name}:{conversationId}"] = (await agent.SerializeSessionAsync(session, cancellationToken: ct)).GetRawText();
    return Results.Ok(new ChatReply(name, conversationId, response.Text, response.Usage?.TotalTokenCount));
}).WithRequestTimeout("agent");

// (4) Streaming with Server-Sent Events: the user sees tokens as they are generated.
app.MapPost("/agents/{name}/stream", (string name, ChatRequest request, IServiceProvider services, CancellationToken ct) =>
{
    AIAgent agent = services.GetRequiredKeyedService<AIAgent>(name);
    return TypedResults.ServerSentEvents(StreamAsync(agent, request.Message ?? "", ct));

    static async IAsyncEnumerable<string> StreamAsync(AIAgent agent, string message, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (AgentResponseUpdate update in agent.RunStreamingAsync(message, cancellationToken: ct))
            if (!string.IsNullOrEmpty(update.Text)) yield return update.Text;
    }
}).WithRequestTimeout("agent");

// (5) One line each: OpenAI-compatible endpoints for the "support" agent.
app.MapOpenAIResponses(support);
app.MapOpenAIChatCompletions(support);

// (6) Kubernetes-style probes: "live" = process is up, "ready" = can serve traffic.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = c => c.Tags.Contains("live") });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });

if (serve)
{
    Console.WriteLine($"Agent service on http://127.0.0.1:5300  (model: {(live ? "LIVE" : "fake")}, API key: {ApiKey})");
    Console.WriteLine("Open requests.http in VS Code (REST Client) or use curl. Ctrl+C to stop.");
    await app.RunAsync();
    return;
}

await app.StartAsync();
string baseUrl = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };
http.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);

Ui.Title("Phase 7 · 01 — Hosting agents in ASP.NET Core");
Ui.Info($"service at {baseUrl}   model: {(live ? "LIVE" : "fake (use --live for the real one)")}");

await Ui.RunDemosAsync(
    ("Demo 1: Register agents with DI, resolve by name", DependencyInjectionAsync),
    ("Demo 2: Your own REST endpoint", RestEndpointAsync),
    ("Demo 3: Conversations over HTTP (stateless server)", ConversationAsync),
    ("Demo 4: Streaming with Server-Sent Events", StreamingAsync),
    ("Demo 5: OpenAI-compatible endpoints", OpenAICompatibleAsync),
    ("Demo 6: Production basics — auth, probes, errors", ProductionBasicsAsync));

await app.StopAsync();

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEMOS (the HTTP client side)
// ═══════════════════════════════════════════════════════════════════════════════════════
async Task DependencyInjectionAsync()
{
    // Each AddAIAgent call registered a KEYED AIAgent singleton.
    AIAgent agent = app.Services.GetRequiredKeyedService<AIAgent>("support");
    Ui.Info($"resolved keyed service 'support' → {agent.GetType().Name} named '{agent.Name}'");

    // In-process use (e.g. from a background job or another service class) — no HTTP involved.
    AgentResponse response = await agent.RunAsync("Where is ORD-1001?");
    Ui.User("Where is ORD-1001?");
    Ui.Agent("support", response.Text);
    Ui.Info("In a controller/service you would inject it:  ([FromKeyedServices(\"support\")] AIAgent agent)");
}

async Task RestEndpointAsync()
{
    await ChatAsync("support", "Where is ORD-1002?", null);
    await ChatAsync("translator", "Good morning, how are you?", null);

    HttpResponseMessage missing = await http.PostAsJsonAsync("/agents/billing/chat", new ChatRequest("hi", null));
    Ui.Warn($"POST /agents/billing/chat → {(int)missing.StatusCode} {missing.ReasonPhrase} (no such agent)");
}

async Task ConversationAsync()
{
    ChatReply first = await ChatAsync("support", "Hi, I'm Asha and my order is ORD-1001.", null);
    Ui.Info($"client keeps only conversationId={first.ConversationId[..8]}…  the server stored the session as JSON");
    await ChatAsync("support", "What was my name again?", first.ConversationId);
    Ui.Info("Because the session is serialized between requests, ANY server instance could answer turn 2 — if the");
    Ui.Info("JSON lived in a shared store. That is exactly lesson 02 (Redis + 2 instances).");
}

async Task StreamingAsync()
{
    using var request = new HttpRequestMessage(HttpMethod.Post, "/agents/support/stream") { Content = JsonContent.Create(new ChatRequest("Explain your refund policy briefly.", null)) };
    using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
    Ui.Info($"Content-Type: {response.Content.Headers.ContentType}");

    using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
    int events = 0;
    Console.Write("  Agent (streamed): ");
    while (await reader.ReadLineAsync() is { } line)
    {
        if (!line.StartsWith("data: ")) continue;
        Console.Write(line["data: ".Length..]);
        events++;
    }
    Console.WriteLine();
    Ui.Info($"{events} SSE events — browsers read these with EventSource / fetch streams");
}

async Task OpenAICompatibleAsync()
{
    Ui.Info("Endpoints added by MapOpenAIResponses / MapOpenAIChatCompletions:");
    foreach (string route in app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
                 .Select(e => e.RoutePattern.RawText ?? "").Where(r => r.Contains("v1")).Distinct())
        Ui.Info("  " + route);

    // (a) Raw Responses API call — what any language/tool would send.
    HttpResponseMessage raw = await http.PostAsJsonAsync("/support/v1/responses", new { model = "support", input = "Where is ORD-1001?" });
    using JsonDocument doc = JsonDocument.Parse(await raw.Content.ReadAsStringAsync());
    string text = string.Concat(doc.RootElement.GetProperty("output").EnumerateArray()
        .Where(o => o.GetProperty("type").GetString() == "message")
        .SelectMany(o => o.GetProperty("content").EnumerateArray()).Select(c => c.GetProperty("text").GetString()));
    Ui.Info($"POST /support/v1/responses → {(int)raw.StatusCode}");
    Ui.Agent("support", text);

    // (b) The official OpenAI SDK pointed at OUR service, wrapped as a MAF agent — a REMOTE agent.
    //     The hosted agent already ran its tools on the SERVER and returns those tool calls for
    //     transparency, so the client must NOT try to execute them again → UseProvidedChatClientAsIs.
    var openAI = new OpenAIClient(new System.ClientModel.ApiKeyCredential(ApiKey), new OpenAIClientOptions { Endpoint = new Uri($"{baseUrl.TrimEnd('/')}/support/v1/") });
    AIAgent remote = new ChatClientAgent(openAI.GetResponsesClient().AsIChatClient("support"),
        new ChatClientAgentOptions { Name = "RemoteSupport", UseProvidedChatClientAsIs = true });
    AgentResponse reply = await remote.RunAsync("Where is ORD-1002?");
    Ui.Info("OpenAI SDK → /support/v1/responses → hosted agent (tools ran on the SERVER):");
    Ui.Agent("RemoteSupport", reply.Text);
}

async Task ProductionBasicsAsync()
{
    using var anonymous = new HttpClient { BaseAddress = new Uri(baseUrl) };
    HttpResponseMessage noKey = await anonymous.PostAsJsonAsync("/agents/support/chat", new ChatRequest("hi", null));
    Ui.Warn($"no API key       → {(int)noKey.StatusCode}  {await noKey.Content.ReadAsStringAsync()}");

    HttpResponseMessage empty = await http.PostAsJsonAsync("/agents/support/chat", new ChatRequest("", null));
    Ui.Warn($"empty message    → {(int)empty.StatusCode}  (ProblemDetails JSON, not a stack trace)");

    foreach (string probe in new[] { "/health/live", "/health/ready" })
    {
        HttpResponseMessage r = await anonymous.GetAsync(probe);
        Ui.Info($"GET {probe,-14} → {(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}   (no key needed: the orchestrator calls this)");
    }
    Ui.Info("Request timeout policy 'agent' = 60 s → a hung model call can't hold a connection forever.");
}

async Task<ChatReply> ChatAsync(string agent, string message, string? conversationId)
{
    HttpResponseMessage response = await http.PostAsJsonAsync($"/agents/{agent}/chat", new ChatRequest(message, conversationId));
    response.EnsureSuccessStatusCode();
    ChatReply reply = (await response.Content.ReadFromJsonAsync<ChatReply>())!;
    Ui.User($"[{agent}] {message}");
    Ui.Agent(agent, $"{reply.Reply}   (tokens: {reply.TotalTokens?.ToString() ?? "n/a"})");
    return reply;
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  SUPPORTING TYPES
// ═══════════════════════════════════════════════════════════════════════════════════════
record ChatRequest(string? Message, string? ConversationId);
record ChatReply(string Agent, string ConversationId, string Reply, long? TotalTokens);

static class OrderTools
{
    [Description("Gets the status of an order, e.g. ORD-1001.")]
    public static string GetOrderStatus([Description("Order id")] string orderId) => orderId.ToUpperInvariant() switch
    {
        "ORD-1001" => "ORD-1001: shipped, arrives Friday",
        "ORD-1002" => "ORD-1002: delivered on Monday",
        _ => $"NOT_FOUND: {orderId}",
    };
}

/// <summary>Readiness: are we configured to call a model? (Real checks might ping the provider or gateway.)</summary>
sealed class ModelConfiguredCheck(IChatClient chatClient) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(chatClient.GetService<ChatClientMetadata>() is { } m
            ? HealthCheckResult.Healthy($"model={m.DefaultModelId}")
            : HealthCheckResult.Unhealthy("no chat client"));
}

/// <summary>Offline stand-in for the LLM so the lesson runs without quota.</summary>
static class DemoModel
{
    public static ScriptedChatClient Create() => new((messages, options) =>
    {
        string prompt = (options?.Instructions ?? "") + string.Join(" ", messages.Where(m => m.Role == ChatRole.System).Select(m => m.Text));
        string user = ScriptedChatClient.LastUserText(messages);

        if (ScriptedChatClient.LastToolResult(messages) is { } tool)
            return ScriptedChatClient.Reply($"Your order {tool.Result}.", 60, 12);
        if (prompt.Contains("French"))
            return ScriptedChatClient.Reply("Bonjour, comment allez-vous ?", 30, 8);
        if (System.Text.RegularExpressions.Regex.Match(user, @"ORD-\d{4}") is { Success: true } id && (options?.Tools?.Count ?? 0) > 0)
            return ScriptedChatClient.CallTool("GetOrderStatus", new Dictionary<string, object?> { ["orderId"] = id.Value });
        if (user.Contains("name", StringComparison.OrdinalIgnoreCase))
        {
            string? name = messages.Where(m => m.Role == ChatRole.User).Select(m => System.Text.RegularExpressions.Regex.Match(m.Text, @"I'm (\w+)")).FirstOrDefault(m => m.Success)?.Groups[1].Value;
            return ScriptedChatClient.Reply(name is null ? "I don't know your name yet." : $"Your name is {name}.", 80, 6);
        }
        if (user.Contains("refund", StringComparison.OrdinalIgnoreCase))
            return ScriptedChatClient.Reply("You can return any item within 30 days for a full refund to the original payment method.", 40, 20);
        return ScriptedChatClient.Reply("Hello! How can I help with your order?", 20, 9);
    });
}

/// <summary>Makes the fake model stream word by word, like a real model does.</summary>
sealed class WordStreamingChatClient(IChatClient inner) : DelegatingChatClient(inner)
{
    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (ChatResponseUpdate update in base.GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            if (update.Contents.Count == 0 || !update.Contents.All(c => c is TextContent))
            {
                yield return update;
                continue;
            }
            foreach (string word in update.Text.Split(' '))
            {
                await Task.Delay(25, cancellationToken);
                yield return new ChatResponseUpdate(update.Role, word + " ") { MessageId = update.MessageId, ResponseId = update.ResponseId, ModelId = update.ModelId };
            }
        }
    }
}
