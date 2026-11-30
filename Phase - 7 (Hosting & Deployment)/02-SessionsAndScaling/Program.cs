// ╔══════════════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 7 · 02 — SESSIONS AND SCALING OUT                                               ║
// ╠══════════════════════════════════════════════════════════════════════════════════════╣
// ║  Production runs SEVERAL copies (instances/pods) of your agent service behind a      ║
// ║  load balancer. Request 1 may hit instance A and request 2 instance B. So the        ║
// ║  conversation (AgentSession) must live OUTSIDE the process, in a shared store.       ║
// ║                                                                                      ║
// ║  SK:   you persisted ChatHistory yourself (serialize → DB) and reloaded it per call.  ║
// ║  MAF:  AgentSessionStore is the abstraction (Get / Save / Delete by key + partitions)║
// ║        and AIHostAgent wires an agent to a store. We implement it on Redis.          ║
// ║                                                                                      ║
// ║  Demos (easy → production):                                                          ║
// ║    1. The problem: in-memory sessions + 2 instances = lost conversations             ║
// ║    2. The fix: RedisAgentSessionStore shared by 3 instances                          ║
// ║    3. Tenant partitions: same conversation id, different tenant → not found           ║
// ║    4. Lifetime: sliding TTL expiry and "forget me" (DELETE)                           ║
// ║    5. Concurrency: two instances, same conversation → lost update; fix with a lock   ║
// ║    6. Resilience: an instance dies, the conversation continues on the others         ║
// ║                                                                                      ║
// ║  Needs Redis:  docker run -d --name maf-redis -p 6379:6379 redis:7-alpine            ║
// ║  Modes: (default) fake model, offline   |   --live  real model                       ║
// ╚══════════════════════════════════════════════════════════════════════════════════════╝
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.AI;
using SessionsAndScaling;
using StackExchange.Redis;

bool live = args.Contains("--live");
await LocalInfra.RequireAsync("Redis", "127.0.0.1", 6379, LocalInfra.RedisDocker);

IConnectionMultiplexer redis = await ConnectionMultiplexer.ConnectAsync(LocalInfra.RedisConnectionString);
string prefix = $"maf:p7-02:{DateTime.UtcNow:HHmmss}:";       // unique per run so demos don't collide
var running = new List<WebApplication>();

Ui.Title("Phase 7 · 02 — Sessions and scaling out");
Ui.Info($"model: {(live ? "LIVE" : "fake (use --live for the real one)")}   redis key prefix: {prefix}");

await Ui.RunDemosAsync(
    ("Demo 1: The problem — in-memory sessions on 2 instances", InMemoryProblemAsync),
    ("Demo 2: Shared Redis session store on 3 instances", SharedRedisAsync),
    ("Demo 3: Tenant partitions", TenantPartitionsAsync),
    ("Demo 4: Sliding TTL and 'forget me'", LifetimeAsync),
    ("Demo 5: Concurrent requests — lost update vs. distributed lock", ConcurrencyAsync),
    ("Demo 6: An instance dies — the conversation survives", InstanceFailureAsync));

foreach (WebApplication app in running) await app.DisposeAsync();
foreach (RedisKey key in redis.GetServers()[0].Keys(pattern: prefix + "*")) await redis.GetDatabase().KeyDeleteAsync(key);

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEMOS
// ═══════════════════════════════════════════════════════════════════════════════════════
async Task InMemoryProblemAsync()
{
    // Each instance has its OWN memory, exactly like two pods would.
    Cluster lb = await StartClusterAsync(["A", "B"], _ => new InMemoryAgentSessionStore());

    ChatReply first = await lb.ChatAsync("contoso", "Hi, my name is Asha.", null);
    HttpResponseMessage second = await lb.SendAsync("contoso", "What is my name?", first.ConversationId);

    Ui.Warn($"turn 2 went to instance {second.Headers.GetValues("X-Instance").First()} → {(int)second.StatusCode} {second.StatusCode}: the session only exists in A's memory");
    Ui.Info("'Sticky sessions' (always route a user to the same pod) hide this until a pod restarts or scales in.");
}

async Task SharedRedisAsync()
{
    var store = new RedisAgentSessionStore(redis, prefix + "sessions:", TimeSpan.FromMinutes(30));
    Cluster lb = await StartClusterAsync(["A", "B", "C"], _ => store);

    ChatReply r = await lb.ChatAsync("contoso", "Hi, my name is Asha.", null);
    r = await lb.ChatAsync("contoso", "I ordered a blue kettle.", r.ConversationId);
    await lb.ChatAsync("contoso", "What is my name?", r.ConversationId);

    RedisKey key = redis.GetServers()[0].Keys(pattern: $"{prefix}sessions:*{r.ConversationId}").Single();
    Ui.Info($"Redis key : {key}");
    Ui.Info($"TTL       : {(await redis.GetDatabase().KeyTimeToLiveAsync(key))?.TotalMinutes:0} min (sliding — refreshed on every save)");
    Ui.Info($"JSON size : {(await redis.GetDatabase().StringLengthAsync(key))} bytes (the serialized AgentSession)");
}

async Task TenantPartitionsAsync()
{
    var store = new RedisAgentSessionStore(redis, prefix + "sessions:", TimeSpan.FromMinutes(30));
    Cluster lb = await StartClusterAsync(["A", "B"], _ => store);

    ChatReply contoso = await lb.ChatAsync("contoso", "My card ends with 4242.", null);
    HttpResponseMessage stolen = await lb.SendAsync("fabrikam", "What card did I use?", contoso.ConversationId);

    Ui.Warn($"fabrikam reuses contoso's conversation id → {(int)stolen.StatusCode} {stolen.StatusCode}");
    Ui.Info("The tenant comes from the authenticated request (here a header, in prod a JWT claim) and is part of the key,");
    Ui.Info("so a leaked or guessed id is useless to another tenant. (Phase 2 · 06 covers the auth side.)");
}

async Task LifetimeAsync()
{
    var shortLived = new RedisAgentSessionStore(redis, prefix + "short:", TimeSpan.FromSeconds(2));
    Cluster lb = await StartClusterAsync(["A", "B"], _ => shortLived);

    ChatReply r = await lb.ChatAsync("contoso", "Hi, my name is Asha.", null);
    await Task.Delay(1200);
    r = await lb.ChatAsync("contoso", "Still there?", r.ConversationId);
    Ui.Info("1.2 s later the conversation is alive — and the save just pushed the expiry 2 s forward (sliding TTL)");

    await Task.Delay(2500);
    HttpResponseMessage expired = await lb.SendAsync("contoso", "Hello again", r.ConversationId);
    Ui.Warn($"after 2.5 s idle → {(int)expired.StatusCode} {expired.StatusCode} (expired automatically, no cleanup job needed)");

    ChatReply fresh = await lb.ChatAsync("contoso", "Hi, my name is Ravi.", null);
    HttpResponseMessage deleted = await lb.DeleteAsync("contoso", fresh.ConversationId);
    HttpResponseMessage gone = await lb.SendAsync("contoso", "What is my name?", fresh.ConversationId);
    Ui.Warn($"DELETE /chat/{{id}} → {(int)deleted.StatusCode}; next turn → {(int)gone.StatusCode}   (GDPR 'right to be forgotten')");
}

async Task ConcurrencyAsync()
{
    foreach (bool useLock in new[] { false, true })
    {
        var store = new RedisAgentSessionStore(redis, prefix + (useLock ? "locked:" : "unlocked:"), TimeSpan.FromMinutes(5));
        Cluster lb = await StartClusterAsync(["A", "B"], _ => store, useLock, modelDelay: TimeSpan.FromMilliseconds(400));

        ChatReply r = await lb.ChatAsync("contoso", "Hi, my name is Asha.", null, print: false);

        // The user double-clicks / two browser tabs: both requests arrive at the same time on different instances.
        await Task.WhenAll(
            lb.SendAsync("contoso", "Add item: kettle", r.ConversationId),
            lb.SendAsync("contoso", "Add item: toaster", r.ConversationId));

        string json = (await redis.GetDatabase().StringGetAsync(redis.GetServers()[0].Keys(pattern: $"{prefix}{(useLock ? "locked:" : "unlocked:")}*{r.ConversationId}").Single())).ToString();
        bool kettle = json.Contains("kettle"), toaster = json.Contains("toaster");
        string verdict = kettle && toaster ? "both turns saved ✔" : $"LOST UPDATE ✖ (kettle={kettle}, toaster={toaster})";
        (useLock ? (Action<string>)Ui.Info : Ui.Warn)($"{(useLock ? "with lock   " : "without lock")} → {verdict}");
    }
    Ui.Info("Both instances loaded the same session, each appended one turn, and the LAST save won.");
    Ui.Info("A per-conversation Redis lock (SET NX + expiry) serialises turns; alternatives: optimistic ETags, or a queue per conversation.");
}

async Task InstanceFailureAsync()
{
    var store = new RedisAgentSessionStore(redis, prefix + "sessions:", TimeSpan.FromMinutes(30));
    Cluster lb = await StartClusterAsync(["A", "B", "C"], _ => store);

    ChatReply r = await lb.ChatAsync("contoso", "Hi, my name is Asha.", null);
    await lb.KillAsync("A");
    Ui.Warn("instance A crashed (or was scaled in / redeployed)");
    r = await lb.ChatAsync("contoso", "I'd like to return my kettle.", r.ConversationId);
    await lb.ChatAsync("contoso", "What is my name?", r.ConversationId);
    Ui.Info("Instances are now cattle, not pets: autoscale them, roll out new versions, restart them — users don't notice.");
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  ONE APP INSTANCE (what you would deploy N times)
// ═══════════════════════════════════════════════════════════════════════════════════════
async Task<(string Name, WebApplication App, string Url)> StartInstanceAsync(string instanceName, AgentSessionStore store, bool useLock, TimeSpan? modelDelay)
{
    WebApplicationBuilder builder = WebApplication.CreateBuilder();
    builder.Logging.SetMinimumLevel(LogLevel.Warning);
    builder.WebHost.UseUrls("http://127.0.0.1:0");

    builder.Services.AddChatClient(live ? AIClients.CreateChatClient() : DemoModel.Create(modelDelay));
    builder.AddAIAgent("support", "You are Contoso support. Remember what the user told you earlier. Be brief.");
    builder.Services.AddSingleton(store);
    builder.Services.AddSingleton(new ConversationLock(redis, prefix));

    WebApplication app = builder.Build();
    app.Use(async (ctx, next) => { ctx.Response.Headers["X-Instance"] = instanceName; await next(ctx); });

    app.MapPost("/chat", async (ChatRequest request, HttpRequest http, IServiceProvider sp, AgentSessionStore sessions, ConversationLock locks, CancellationToken ct) =>
    {
        if (http.Headers["X-Tenant"].ToString() is not { Length: > 0 } tenant) return Results.Problem("X-Tenant header required", statusCode: 401);

        // AIHostAgent = agent + session store. Keys are (conversation id + partitions).
        var agent = new AIHostAgent(sp.GetRequiredKeyedService<AIAgent>("support"), sessions, "support");
        string conversationId = request.ConversationId ?? Guid.NewGuid().ToString("N");
        AgentSessionStoreKey key = new AgentSessionStoreKey(conversationId, null).WithPartition("tenant", tenant);

        await using IAsyncDisposable? held = useLock ? await locks.AcquireAsync($"{tenant}:{conversationId}", TimeSpan.FromSeconds(10), ct) : null;
        if (useLock && held is null) return Results.Problem("conversation busy, retry", statusCode: 409);

        AgentSession session;
        if (request.ConversationId is null)
            session = await agent.GetOrCreateSessionAsync(key, ct);
        else if (await sessions.GetSessionAsync(agent, key, ct) is { } existing)
            session = existing;
        else
            return Results.Problem("unknown or expired conversation", statusCode: 404);

        AgentResponse response = await agent.RunAsync(request.Message, session, cancellationToken: ct);
        await agent.SaveSessionAsync(key, session, ct);
        return Results.Ok(new ChatReply(conversationId, response.Text));
    });

    app.MapDelete("/chat/{conversationId}", async (string conversationId, HttpRequest http, IServiceProvider sp, AgentSessionStore sessions, CancellationToken ct) =>
    {
        string tenant = http.Headers["X-Tenant"].ToString();
        AgentSessionStoreKey key = new AgentSessionStoreKey(conversationId, null).WithPartition("tenant", tenant);
        await sessions.DeleteSessionAsync(new AIHostAgent(sp.GetRequiredKeyedService<AIAgent>("support"), sessions, "support"), key, ct);
        return Results.NoContent();
    });

    await app.StartAsync();
    running.Add(app);
    string url = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
    return (instanceName, app, url);
}

async Task<Cluster> StartClusterAsync(string[] names, Func<string, AgentSessionStore> storeFor, bool useLock = false, TimeSpan? modelDelay = null)
{
    var instances = new List<(string, WebApplication, string)>();
    foreach (string name in names) instances.Add(await StartInstanceAsync(name, storeFor(name), useLock, modelDelay));
    Ui.Info($"started instances {string.Join(", ", names)} behind a round-robin load balancer");
    return new Cluster(instances);
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  SUPPORTING TYPES
// ═══════════════════════════════════════════════════════════════════════════════════════
record ChatRequest(string Message, string? ConversationId);
record ChatReply(string ConversationId, string Reply);

/// <summary>A tiny round-robin load balancer — what Kubernetes / Container Apps / App Gateway do for you.</summary>
sealed class Cluster(List<(string Name, WebApplication App, string Url)> instances)
{
    private readonly List<(string Name, WebApplication App, HttpClient Http)> _alive =
        [.. instances.Select(i => (i.Name, i.App, new HttpClient { BaseAddress = new Uri(i.Url) }))];
    private int _next;

    private (string Name, WebApplication App, HttpClient Http) Pick()
    {
        lock (_alive) return _alive[_next++ % _alive.Count];
    }

    public Task<HttpResponseMessage> SendAsync(string tenant, string message, string? conversationId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/chat") { Content = JsonContent.Create(new ChatRequest(message, conversationId)) };
        request.Headers.Add("X-Tenant", tenant);
        return Pick().Http.SendAsync(request);
    }

    public Task<HttpResponseMessage> DeleteAsync(string tenant, string conversationId)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, $"/chat/{conversationId}");
        request.Headers.Add("X-Tenant", tenant);
        return Pick().Http.SendAsync(request);
    }

    public async Task<ChatReply> ChatAsync(string tenant, string message, string? conversationId, bool print = true)
    {
        HttpResponseMessage response = await SendAsync(tenant, message, conversationId);
        string instance = response.Headers.GetValues("X-Instance").First();
        if (response.StatusCode != HttpStatusCode.OK) throw new InvalidOperationException($"instance {instance} returned {(int)response.StatusCode}");
        ChatReply reply = (await response.Content.ReadFromJsonAsync<ChatReply>())!;
        if (print)
        {
            Ui.User($"[{tenant}] {message}");
            Ui.Agent($"instance {instance}", reply.Reply);
        }
        return reply;
    }

    public async Task KillAsync(string name)
    {
        lock (_alive) _alive.RemoveAll(i => i.Name == name);
        await instances.Single(i => i.Name == name).App.StopAsync();
    }
}

/// <summary>Offline stand-in for the LLM: it can only "remember" what is in the conversation history it receives.</summary>
static partial class DemoModel
{
    public static ScriptedChatClient Create(TimeSpan? delay) => new(async (messages, _, ct) =>
    {
        if (delay is { } d) await Task.Delay(d, ct);
        string user = ScriptedChatClient.LastUserText(messages);
        string? name = messages.Where(m => m.Role == ChatRole.User).Select(m => NamePattern().Match(m.Text)).LastOrDefault(m => m.Success)?.Groups[1].Value;
        int earlier = messages.Count(m => m.Role == ChatRole.User) - 1;

        if (user.Contains("my name is", StringComparison.OrdinalIgnoreCase)) return ScriptedChatClient.Reply($"Nice to meet you, {name}!");
        if (user.Contains("What is my name", StringComparison.OrdinalIgnoreCase))
            return ScriptedChatClient.Reply(name is null ? "Sorry, I don't know your name." : $"Your name is {name}. (I can see {earlier} earlier messages.)");
        return ScriptedChatClient.Reply($"Noted. (I can see {earlier} earlier messages in this conversation.)");
    });

    [GeneratedRegex(@"my name is (\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex NamePattern();
}
