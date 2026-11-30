// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 8 · 03 — CAPSTONE: a production-ready multi-tenant support agent      ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  Everything from Phases 1–8 in ONE deployable service:                       ║
// ║                                                                              ║
// ║    Layer 1  Security.cs        API key → tenant, plan, permissions (claims)  ║
// ║    Layer 2  SupportService.cs  per-tenant rate limiting (429 + Retry-After)  ║
// ║    Layer 3  SupportAgent.cs    agent per tenant: least-privilege tools,     ║
// ║                                tenant-scoped data, injection + PII guards,  ║
// ║                                audit log of every tool call                  ║
// ║    Layer 4  ModelPipeline.cs   token budgets + cost tracking (Redis),        ║
// ║                                OpenTelemetry, primary → backup fallback      ║
// ║    Layer 5  SupportAgent.cs    Redis sessions keyed by tenant (any instance) ║
// ║    Layer 6  SupportService.cs  OTel traces, JSON logs, health checks,        ║
// ║                                problem+json errors                           ║
// ║                                                                              ║
// ║  MODES                                                                       ║
// ║    (default)  verify: start the service, run 7 scenario demos over HTTP      ║
// ║    --serve    run on http://localhost:5800 (use requests.http)               ║
// ║    --live     real models (primary + FallbackModel) instead of the fakes     ║
// ║                                                                              ║
// ║  NEEDS: Redis  →  docker run -d --name maf-redis -p 6379:6379 redis:7-alpine ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.Diagnostics;
using MafLearning.Shared;
using Microsoft.AspNetCore.Hosting.Server.Features;
using ProductionCaseStudy;

bool live = args.Contains("--live");
bool serve = args.Contains("--serve");

Ui.Title("Phase 8 · 03 — Capstone: production-ready support agent");
await LocalInfra.RequireAsync("Redis", "localhost", 6379, LocalInfra.RedisDocker);
Ui.Info(live ? "Models: LIVE (primary + fallback from appsettings)" : "Models: offline fakes 'primary-model' / 'backup-model' (add --live for real ones)");

if (serve)
{
    WebApplication server = SupportService.Build(new ServiceOptions("http://localhost:5800", "maf:capstone:", live, Quiet: false));
    Ui.Info("Listening on http://localhost:5800 — open requests.http. API keys are in Security.cs. Ctrl+C to stop.");
    await server.RunAsync();
    return;
}

var spans = new List<Activity>();
string redisPrefix = $"maf:capstone:verify-{DateTime.UtcNow:HHmmss}:";
await using WebApplication app = SupportService.Build(new ServiceOptions("http://127.0.0.1:0", redisPrefix, live, Quiet: true, spans));
await app.StartAsync();
string baseUrl = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
    .Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/');
Ui.Info($"Service running at {baseUrl}   ·   Redis key prefix {redisPrefix}");

var scenarios = new Scenarios(baseUrl, app.Services, spans, redisPrefix);
try
{
    await Ui.RunDemosAsync(
        ("Demo 1: Health checks and authentication", scenarios.HealthAndAuthAsync),
        ("Demo 2: Redis sessions and tenant isolation", scenarios.SessionsAndIsolationAsync),
        ("Demo 3: Least-privilege tools + audit log", scenarios.ToolPermissionsAsync),
        ("Demo 4: Guardrails (prompt injection, PII, input limits)", scenarios.GuardrailsAsync),
        ("Demo 5: Model outage -> automatic fallback", scenarios.FallbackAsync),
        ("Demo 6: Rate limits, token budgets and cost per tenant", scenarios.RateLimitsAndBudgetsAsync),
        ("Demo 7: One request, end-to-end OpenTelemetry trace", scenarios.TracingAsync));
}
finally
{
    await scenarios.CleanupAsync();
    await app.StopAsync();
}
