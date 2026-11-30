// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 6 · 10 — LLM GATEWAY                                                    ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT IT IS                                                                  ║
// ║    One internal service that ALL apps call instead of calling OpenAI/Azure/  ║
// ║    OpenRouter directly. It speaks the OpenAI API, so any SDK or agent works  ║
// ║    by changing only the endpoint and key.                                     ║
// ║    Real products: Azure API Management AI Gateway, LiteLLM, Portkey, Kong AI. ║
// ║                                                                              ║
// ║  WHY COMPANIES USE ONE                                                       ║
// ║    • provider keys never leave the gateway (apps get VIRTUAL keys)           ║
// ║    • rate limits, budgets and cost reports per team/tenant in one place      ║
// ║    • caching, fallback and model aliases ("smart", "fast") for every app    ║
// ║    • swap providers without redeploying apps                                 ║
// ║                                                                              ║
// ║  THIS LESSON = everything from lessons 07–09, assembled as a service         ║
// ║    Gateway.cs  → the 7-step pipeline (read its header first)                 ║
// ║    Program.cs  → ASP.NET endpoint + client demos from simple to advanced     ║
// ║                                                                              ║
// ║  Modes:  (default) offline fake upstream models + demos                      ║
// ║          --live    real OpenRouter models behind the gateway + demos         ║
// ║          --serve   just run the gateway on http://127.0.0.1:5199             ║
// ║  Needs Redis:  docker run -d --name maf-redis -p 6379:6379 redis:7-alpine    ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ClientModel;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LLMGateway;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.AI;
using OpenAI;
using StackExchange.Redis;

bool live = args.Contains("--live");
bool serveOnly = args.Contains("--serve");

await LocalInfra.RequireAsync("Redis", "127.0.0.1", 6379, LocalInfra.RedisDocker);

// ── 1. Build the gateway service ──────────────────────────────────────────────────────
WebApplicationBuilder builder = WebApplication.CreateBuilder();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.UseUrls(serveOnly ? "http://127.0.0.1:5199" : "http://127.0.0.1:0");

var gatewayOptions = new GatewayOptions { RedisPrefix = serveOnly ? "gw:" : $"gw:{DateTime.UtcNow.Ticks}:" };
var fakeUpstreams = new FakeUpstreams();

builder.Services.AddSingleton(gatewayOptions);
builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(LocalInfra.RedisConnectionString));
builder.Services.AddSingleton<IUpstreams>(live ? new LiveUpstreams() : fakeUpstreams);
builder.Services.AddSingleton<GatewayPipeline>();

WebApplication app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.MapGet("/v1/models", (HttpRequest req, GatewayOptions o) =>
    o.Keys.TryGetValue(BearerToken(req) ?? "", out VirtualKey? key)
        ? Results.Json(new { @object = "list", data = key.AllowedAliases.Select(a => new { id = a, @object = "model", owned_by = "gateway" }) })
        : Results.Json(Wire.Error("invalid_api_key", "Unknown virtual key."), statusCode: 401));

app.MapPost("/v1/chat/completions", async (HttpRequest req, HttpResponse res, ChatCompletionRequest body, GatewayPipeline gateway, CancellationToken ct) =>
{
    if (body.Stream == true)
        return Results.Json(Wire.Error("unsupported", "This teaching gateway does not stream. Production gateways proxy SSE too."), statusCode: 400);

    var chatOptions = new ChatOptions { Temperature = body.Temperature, MaxOutputTokens = body.MaxCompletionTokens ?? body.MaxTokens };
    try
    {
        GatewayResult result = await gateway.HandleAsync(BearerToken(req), body.Model, body.ToChatMessages(), chatOptions, ct);
        res.Headers["x-gateway-model"] = result.Model;
        res.Headers["x-gateway-cache"] = result.CacheHit ? "HIT" : "MISS";
        res.Headers["x-gateway-cost-usd"] = result.CostUsd.ToString("0.000000");
        return Results.Json(Wire.Completion(result), Wire.Json);
    }
    catch (GatewayException ex)
    {
        if (ex.RetryAfter is { } wait) res.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString();
        return Results.Json(Wire.Error(ex.Code, ex.Message), statusCode: ex.Status);
    }
});

app.MapGet("/admin/spend/{tenant}", async (string tenant, GatewayPipeline gateway) =>
    Results.Ok(new { tenant, spentUsd = await gateway.SpentAsync(tenant) }));

if (serveOnly)
{
    Console.WriteLine($"LLM gateway listening on http://127.0.0.1:5199  (upstream: {(live ? "LIVE OpenRouter" : "fake models")})");
    Console.WriteLine("Try:  curl http://127.0.0.1:5199/v1/chat/completions -H \"Authorization: Bearer vk-contoso-prod\" -H \"Content-Type: application/json\" -d \"{\\\"model\\\":\\\"fast\\\",\\\"messages\\\":[{\\\"role\\\":\\\"user\\\",\\\"content\\\":\\\"hi\\\"}]}\"");
    await app.RunAsync();
    return;
}

await app.StartAsync();
string baseUrl = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();

// ── 2. Use it, from simple to advanced ────────────────────────────────────────────────
Ui.Title("Phase 6 · 10 — LLM gateway");
Ui.Info($"gateway at {baseUrl}   upstream: {(live ? "LIVE OpenRouter models" : "fake models (use --live for real ones)")}");

using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

await Ui.RunDemosAsync(
    ("Demo 1: Raw HTTP — the OpenAI wire format", RawHttpAsync),
    ("Demo 2: A MAF agent through the gateway", AgentThroughGatewayAsync),
    ("Demo 3: Gateway cache (Redis, tenant-scoped)", CacheAsync),
    ("Demo 4: Virtual keys — 401 and 403", AuthAsync),
    ("Demo 5: Per-tenant rate limit — 429 + Retry-After", RateLimitAsync),
    ("Demo 6: Automatic fallback when the primary model is down", FallbackAsync),
    ("Demo 7: Cost tracking and budgets — 402", BudgetAsync));

await app.StopAsync();

// ── Helpers ───────────────────────────────────────────────────────────────────────────
static string? BearerToken(HttpRequest req) =>
    AuthenticationHeaderValue.TryParse(req.Headers.Authorization, out var h) && h.Scheme == "Bearer" ? h.Parameter : null;

async Task<HttpResponseMessage> PostAsync(string key, string alias, string question)
{
    using var msg = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions")
    {
        Content = JsonContent.Create(new { model = alias, messages = new[] { new { role = "user", content = question } } }),
    };
    msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
    return await http.SendAsync(msg);
}

static string H(HttpResponseMessage r, string name) => r.Headers.TryGetValues(name, out var v) ? string.Join(",", v) : "-";

static async Task<string> AnswerOrError(HttpResponseMessage r)
{
    using JsonDocument doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
    return doc.RootElement.TryGetProperty("choices", out JsonElement c)
        ? c[0].GetProperty("message").GetProperty("content").GetString()!
        : doc.RootElement.GetProperty("error").GetProperty("message").GetString()!;
}

// ── Demo 1 ────────────────────────────────────────────────────────────────────────────
async Task RawHttpAsync()
{
    Ui.Info("POST /v1/chat/completions   Authorization: Bearer vk-contoso-prod");
    Ui.Info("{ \"model\": \"fast\", \"messages\": [{ \"role\": \"user\", \"content\": \"What is an LLM gateway?\" }] }");
    HttpResponseMessage r = await PostAsync("vk-contoso-prod", "fast", "What is an LLM gateway?");
    Ui.Info($"→ {(int)r.StatusCode}  model={H(r, "x-gateway-model")}  cache={H(r, "x-gateway-cache")}  cost=${H(r, "x-gateway-cost-usd")}");
    Ui.Agent("gateway", await AnswerOrError(r));
    Ui.Info("The app asked for the ALIAS 'fast'; the gateway chose the real model and held the real API key.");
}

// ── Demo 2 ────────────────────────────────────────────────────────────────────────────
async Task AgentThroughGatewayAsync()
{
    // The ONLY change vs. Phase 1: endpoint = gateway, key = virtual key, model = alias.
    var client = new OpenAIClient(new ApiKeyCredential("vk-contoso-prod"), new OpenAIClientOptions { Endpoint = new Uri($"{baseUrl}/v1") });
    AIAgent agent = client.GetChatClient("smart").AsIChatClient()
        .AsAIAgent(name: "Assistant", instructions: "Answer in one sentence.");

    Ui.User("Why put a gateway in front of LLMs?");
    AgentResponse response = await agent.RunAsync("Why put a gateway in front of LLMs?");
    Ui.Agent("Assistant", response.Text);
    Ui.Info($"usage reported back through the gateway: in={response.Usage?.InputTokenCount} out={response.Usage?.OutputTokenCount}");
}

// ── Demo 3 ────────────────────────────────────────────────────────────────────────────
async Task CacheAsync()
{
    for (int i = 1; i <= 2; i++)
    {
        HttpResponseMessage r = await PostAsync("vk-contoso-prod", "fast", "List three cache eviction policies.");
        Ui.Info($"contoso call {i}: cache={H(r, "x-gateway-cache")}  cost=${H(r, "x-gateway-cost-usd")}");
    }
    HttpResponseMessage other = await PostAsync("vk-fabrikam-free", "fast", "List three cache eviction policies.");
    Ui.Info($"fabrikam same question: cache={H(other, "x-gateway-cache")}  ← other tenant never sees contoso's entries");
}

// ── Demo 4 ────────────────────────────────────────────────────────────────────────────
async Task AuthAsync()
{
    HttpResponseMessage bad = await PostAsync("sk-stolen-or-typo", "fast", "hi");
    Ui.Warn($"unknown key        → {(int)bad.StatusCode}: {await AnswerOrError(bad)}");
    HttpResponseMessage denied = await PostAsync("vk-fabrikam-free", "smart", "hi");
    Ui.Warn($"free plan, 'smart' → {(int)denied.StatusCode}: {await AnswerOrError(denied)}");
    using var models = new HttpRequestMessage(HttpMethod.Get, "/v1/models");
    models.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "vk-fabrikam-free");
    Ui.Info($"GET /v1/models as fabrikam → {await (await http.SendAsync(models)).Content.ReadAsStringAsync()}");
}

// ── Demo 5 ────────────────────────────────────────────────────────────────────────────
async Task RateLimitAsync()
{
    // fabrikam's plan: 3 requests per minute. Demo 3 used 1; demo 4's 403s never reached the limiter (step ② < ③).
    for (int i = 1; i <= 3; i++)
    {
        HttpResponseMessage r = await PostAsync("vk-fabrikam-free", "fast", $"question {i}");
        string extra = r.Headers.RetryAfter is { } ra ? $"  Retry-After: {ra.Delta?.TotalSeconds}s" : "";
        Ui.Info($"fabrikam request → {(int)r.StatusCode}{extra}");
    }
    HttpResponseMessage contoso = await PostAsync("vk-contoso-prod", "fast", "still fine?");
    Ui.Info($"contoso request  → {(int)contoso.StatusCode}  (separate limit)");
    Ui.Info("Counters live in Redis (INCR + EXPIRE), so 10 gateway replicas enforce ONE shared limit.");
}

// ── Demo 6 ────────────────────────────────────────────────────────────────────────────
async Task FallbackAsync()
{
    if (live) { Ui.Info("(live mode) fallback happens automatically if the primary returns 429/5xx."); }
    else fakeUpstreams.PrimaryDown = true;

    HttpResponseMessage r = await PostAsync("vk-contoso-prod", "smart", "Summarise the incident runbook.");
    Ui.Info($"alias 'smart' = [{string.Join(" → ", gatewayOptions.Routes["smart"].Models)}]");
    Ui.Info($"→ {(int)r.StatusCode} served by {H(r, "x-gateway-model")}");
    Ui.Agent("gateway", await AnswerOrError(r));
    fakeUpstreams.PrimaryDown = false;
}

// ── Demo 7 ────────────────────────────────────────────────────────────────────────────
async Task BudgetAsync()
{
    foreach (string tenant in new[] { "contoso", "fabrikam" })
        Ui.Info($"GET /admin/spend/{tenant} → {await http.GetStringAsync($"/admin/spend/{tenant}")}");

    // tailspin is on a trial with a $0.0001 budget.
    for (int i = 1; i <= 3; i++)
    {
        HttpResponseMessage r = await PostAsync("vk-tailspin-trial", "smart", $"Write a long report number {i}.");
        Ui.Info($"tailspin call {i} → {(int)r.StatusCode} {((int)r.StatusCode == 200 ? $"cost ${H(r, "x-gateway-cost-usd")}" : await AnswerOrError(r))}");
        if ((int)r.StatusCode != 200) break;
    }
}
