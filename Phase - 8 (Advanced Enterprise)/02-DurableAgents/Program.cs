// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 8 · 02 — DURABLE AGENTS (Durable Task Scheduler)                       ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHY                                                                         ║
// ║    Phase 8 · 01 built crash recovery BY HAND (checkpoints, supervisor,       ║
// ║    "where was I?"). The Durable Task extension does all of that for you:     ║
// ║      • agent sessions live in the scheduler, not in your process memory     ║
// ║      • orchestrations are replayed after a crash — finished steps are skipped║
// ║      • any worker can continue the work → scale out / survive node loss    ║
// ║      • timers + external events → long-running human-in-the-loop flows      ║
// ║                                                                              ║
// ║  SK → MAF                                                                    ║
// ║    SK had no built-in durable agents (you used Durable Functions yourself). ║
// ║    MAF: services.ConfigureDurableAgents(o => o.AddAIAgent(agent), …)        ║
// ║                                                                              ║
// ║  DEMOS (easy → production)                                                   ║
// ║    1. Durable agent session  – the conversation is stored in the scheduler ║
// ║    2. Survive a host restart – new process, same session id, same memory    ║
// ║    3. Orchestration chaining – writer agent → editor agent, replay-safe     ║
// ║    4. Parallel fan-out       – three reviewer agents at once, then fan-in   ║
// ║    5. Human approval + retry – wait for an external event, retry activity   ║
// ║    6. Worker crash mid-flow  – a NEW worker finishes the orchestration      ║
// ║                                                                              ║
// ║  NEEDS: Durable Task Scheduler emulator (Docker), no LLM key:               ║
// ║    docker run -d --name maf-dts -p 8080:8080 -p 8082:8082 \                 ║
// ║        mcr.microsoft.com/dts/dts-emulator:latest                            ║
// ║    Dashboard: http://localhost:8082                                          ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.Text.Json;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.DurableTask;
using Microsoft.DurableTask;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

Ui.Title("Phase 8 · 02 — Durable agents (Durable Task Scheduler)");
bool live = args.Contains("--live", StringComparer.OrdinalIgnoreCase);
Ui.Info($"Agent behavior: {(live ? "real configured LLM (--live)" : "scripted offline fakes")}");
await LocalInfra.RequireAsync("Durable Task Scheduler emulator", "localhost", 8080, LocalInfra.DtsDocker);
Ui.Info($"Scheduler: {LocalInfra.DurableTaskSchedulerConnectionString}   ·   dashboard: http://localhost:8082");

string runTag = DateTime.UtcNow.ToString("HHmmss");   // unique instance ids per run of the lesson

await Ui.RunDemosAsync(
    ("Demo 1: A durable agent session", DurableSessionAsync),
    ("Demo 2: The session survives a host restart", HostRestartAsync),
    ("Demo 3: Orchestration chaining (writer -> editor)", ChainingAsync),
    ("Demo 4: Parallel fan-out / fan-in", FanOutAsync),
    ("Demo 5: Human approval (external event) + activity retry", HumanApprovalAsync),
    ("Demo 6: Worker crashes mid-orchestration, another worker finishes", WorkerCrashAsync));

// ── Demo 1 ────────────────────────────────────────────────────────────────────────────
// Register a normal AIAgent as "durable". Calls go through a PROXY: the message is sent to
// the scheduler, a worker runs the agent, and the history is stored in a durable entity.
async Task DurableSessionAsync()
{
    using IHost host = await DurableHost.StartAsync(o => o.AddAIAgent(Agents.Concierge(live), timeToLive: TimeSpan.FromHours(1)));

    AIAgent concierge = host.Services.GetDurableAgentProxy("Concierge");
    AgentSession session = await concierge.CreateSessionAsync();
    Ui.Info($"Session id (entity in the scheduler): {(await concierge.SerializeSessionAsync(session)).GetRawText()}");

    foreach (string message in new[] { "Hi, my name is Asha.", "What is my name?" })
    {
        Ui.User(message);
        AgentResponse response = await concierge.RunAsync(message, session);
        Ui.Agent("Concierge", response.Text);
    }
    Ui.Info("Open the dashboard → Agents/Entities to see this conversation stored outside the process.");
}

// ── Demo 2 ────────────────────────────────────────────────────────────────────────────
// Only the session id is kept by the caller (cookie, DB row, URL…). The process dies, a new
// process starts, and the conversation continues — because the history never lived in RAM.
async Task HostRestartAsync()
{
    string savedSession;
    using (IHost host1 = await DurableHost.StartAsync(o => o.AddAIAgent(Agents.Concierge(live))))
    {
        AIAgent concierge = host1.Services.GetDurableAgentProxy("Concierge");
        AgentSession session = await concierge.CreateSessionAsync();
        Ui.User("I'm Vikram and I prefer aisle seats.");
        Ui.Agent("Concierge", (await concierge.RunAsync("I'm Vikram and I prefer aisle seats.", session)).Text);

        savedSession = (await concierge.SerializeSessionAsync(session)).GetRawText();
        await host1.StopAsync();
    }
    Ui.Warn($"Host 1 stopped. The caller only kept: {savedSession}");

    using IHost host2 = await DurableHost.StartAsync(o => o.AddAIAgent(Agents.Concierge(live)));
    AIAgent restarted = host2.Services.GetDurableAgentProxy("Concierge");
    AgentSession resumed = await restarted.DeserializeSessionAsync(JsonDocument.Parse(savedSession).RootElement);

    Ui.User("What is my name?");
    Ui.Agent("Concierge (host 2)", (await restarted.RunAsync("What is my name?", resumed)).Text);
}

// ── Demo 3 ────────────────────────────────────────────────────────────────────────────
// An orchestration is ordinary C#. Each agent call is a durable step: its result is recorded,
// so if the worker restarts the orchestration is REPLAYED and finished calls are not re-run.
async Task ChainingAsync()
{
    using IHost host = await DurableHost.StartAsync(
        o => { o.AddAIAgent(Agents.Writer(live)); o.AddAIAgent(Agents.Editor(live)); },
        tasks => tasks.AddOrchestratorFunc<string, string>("WriteAndEdit", async (context, topic) =>
        {
            DurableAIAgent writer = context.GetAgent("Writer");
            DurableAIAgent editor = context.GetAgent("Editor");

            AgentResponse draft = await writer.RunAsync($"Write a short post about {topic}", await writer.CreateSessionAsync());
            AgentResponse final = await editor.RunAsync(draft.Text, await editor.CreateSessionAsync());
            return final.Text;
        }));

    string result = await RunOrchestrationAsync<string>(host, "WriteAndEdit", "durable agents", $"chain-{runTag}");
    Ui.Agent("orchestration", result);
}

// ── Demo 4 ────────────────────────────────────────────────────────────────────────────
// Start several agent calls, then await them together. In production the calls can run on
// different worker machines; the orchestration only resumes when all results are recorded.
async Task FanOutAsync()
{
    string[] reviewers = ["SecurityReviewer", "PerformanceReviewer", "StyleReviewer"];
    using IHost host = await DurableHost.StartAsync(
        o => { foreach (string name in reviewers) o.AddAIAgent(Agents.Reviewer(name, live)); },
        tasks => tasks.AddOrchestratorFunc<string, string>("ReviewCode", async (context, code) =>
        {
            Task<AgentResponse>[] reviews = [.. reviewers.Select(async name =>
            {
                DurableAIAgent agent = context.GetAgent(name);
                return await agent.RunAsync($"Review this code:\n{code}", await agent.CreateSessionAsync());
            })];
            AgentResponse[] results = await Task.WhenAll(reviews);   // fan-in
            return string.Join("\n", results.Select(r => r.Text));
        }));

    string summary = await RunOrchestrationAsync<string>(host, "ReviewCode", "var sql = \"SELECT * FROM users WHERE id=\" + id;", $"review-{runTag}");
    Ui.Agent("reviews", summary);
}

// ── Demo 5 ────────────────────────────────────────────────────────────────────────────
// The orchestration drafts a post, then WAITS for a human (could be days — no thread is held,
// the worker can even restart). After approval, "Publish" is an activity with a retry policy
// because the CMS is flaky.
async Task HumanApprovalAsync()
{
    int publishAttempts = 0;
    using IHost host = await DurableHost.StartAsync(
        o => o.AddAIAgent(Agents.Writer(live)),
        tasks =>
        {
            tasks.AddOrchestratorFunc<string, string>("PublishWithApproval", async (context, topic) =>
            {
                DurableAIAgent writer = context.GetAgent("Writer");
                AgentResponse draft = await writer.RunAsync($"Write a short post about {topic}", await writer.CreateSessionAsync());

                context.SetCustomStatus(new { stage = "waiting-for-approval", draft = draft.Text });
                Approval approval;
                try
                {
                    approval = await context.WaitForExternalEvent<Approval>("Approval", TimeSpan.FromDays(3));
                }
                catch (TaskCanceledException)
                {
                    return "No answer within 3 days — draft discarded.";
                }
                if (!approval.Approved) return $"Rejected by {approval.By}: {approval.Comment}";

                context.SetCustomStatus(new { stage = "publishing" });
                var retry = new RetryPolicy(maxNumberOfAttempts: 4, firstRetryInterval: TimeSpan.FromMilliseconds(500), backoffCoefficient: 2);
                string url = await context.CallActivityAsync<string>("Publish", draft.Text, TaskOptions.FromRetryPolicy(retry));
                return $"Approved by {approval.By} and published at {url}";
            });
            tasks.AddActivityFunc<string, string>("Publish", (_, post) =>
            {
                if (++publishAttempts < 3) { Ui.Warn($"   Publish attempt {publishAttempts}: CMS returned 503"); throw new HttpRequestException("CMS 503"); }
                Ui.Info($"   Publish attempt {publishAttempts}: OK");
                return "https://blog.contoso.com/posts/durable-agents";
            });
        });

    DurableTaskClient client = host.Services.GetRequiredService<DurableTaskClient>();
    string instanceId = await client.ScheduleNewOrchestrationInstanceAsync("PublishWithApproval", "durable agents",
        new StartOrchestrationOptions($"approval-{runTag}"));

    // A UI / Teams card / email link would poll the status and show the draft to a manager.
    OrchestrationMetadata? status;
    do
    {
        await Task.Delay(300);
        status = await client.GetInstanceAsync(instanceId, getInputsAndOutputs: true);
    } while (status?.SerializedCustomStatus?.Contains("waiting-for-approval") != true);

    Ui.Warn($"⏸  Orchestration {instanceId} is waiting for a human. Custom status: {status.SerializedCustomStatus}");
    Ui.Info("👔 Manager clicks APPROVE (client.RaiseEventAsync)…");
    await client.RaiseEventAsync(instanceId, "Approval", new Approval(true, "Priya", "Looks good"));

    OrchestrationMetadata done = await WaitAsync(client, instanceId);
    Ui.Agent("orchestration", done.ReadOutputAs<string>()!);
}

// ── Demo 6 ────────────────────────────────────────────────────────────────────────────
// Worker 1 finishes step 1, then dies during step 2. The scheduler still owns the
// orchestration; worker 2 connects, replays the history (step 1 is NOT executed again)
// and runs step 2 to completion. This is how durable execution scales across machines.
async Task WorkerCrashAsync()
{
    var executions = new Dictionary<string, int>();
    var step2Started = new TaskCompletionSource();

    void Register(Microsoft.DurableTask.DurableTaskRegistry tasks, bool slowStep2)
    {
        tasks.AddOrchestratorFunc<string, string>("NightlyReport", async (context, day) =>
        {
            string data = await context.CallActivityAsync<string>("ExtractData", day);
            string report = await context.CallActivityAsync<string>("SummarizeWithLlm", data);
            return report;
        });
        tasks.AddActivityFunc<string, string>("ExtractData", (_, day) =>
        {
            Count("ExtractData");
            return $"1,284 orders on {day}";
        });
        tasks.AddActivityFunc<string, string>("SummarizeWithLlm", async (_, data) =>
        {
            Count("SummarizeWithLlm");
            if (slowStep2)
            {
                step2Started.TrySetResult();
                await Task.Delay(TimeSpan.FromMinutes(5));   // worker 1 will be killed long before this ends
            }
            return $"Report: {data}. Revenue up 4% vs last week.";
        });
    }

    void Count(string name) { lock (executions) executions[name] = executions.GetValueOrDefault(name) + 1; Ui.Info($"   ▶ {name} (worker {currentWorker})"); }

    string instanceId = $"nightly-{runTag}";
    currentWorker = 1;
    IHost worker1 = await DurableHost.StartAsync(_ => { }, tasks => Register(tasks, slowStep2: true));
    DurableTaskClient client1 = worker1.Services.GetRequiredService<DurableTaskClient>();
    await client1.ScheduleNewOrchestrationInstanceAsync("NightlyReport", "2025-06-01", new StartOrchestrationOptions(instanceId));

    await step2Started.Task.WaitAsync(TimeSpan.FromSeconds(30));
    Ui.Warn("💥 Worker 1 crashes during SummarizeWithLlm");
    using (var stopNow = new CancellationTokenSource(TimeSpan.FromMilliseconds(200)))
    {
        try { await worker1.StopAsync(stopNow.Token); } catch (OperationCanceledException) { }
    }
    worker1.Dispose();

    currentWorker = 2;
    Ui.Info("Worker 2 starts and connects to the same task hub…");
    using IHost worker2 = await DurableHost.StartAsync(_ => { }, tasks => Register(tasks, slowStep2: false));
    OrchestrationMetadata done = await WaitAsync(worker2.Services.GetRequiredService<DurableTaskClient>(), instanceId, TimeSpan.FromMinutes(2));

    Ui.Agent("orchestration", done.ReadOutputAs<string>()!);
    Ui.Info("Activity executions: " + string.Join(", ", executions.Select(kv => $"{kv.Key}={kv.Value}")) +
            "  (ExtractData ran once — its result was replayed from history)");
}

// ── helpers ───────────────────────────────────────────────────────────────────────────
static async Task<T> RunOrchestrationAsync<T>(IHost host, string name, object input, string instanceId)
{
    DurableTaskClient client = host.Services.GetRequiredService<DurableTaskClient>();
    await client.ScheduleNewOrchestrationInstanceAsync(name, input, new StartOrchestrationOptions(instanceId));
    Ui.Info($"Scheduled orchestration '{name}' as instance {instanceId}");
    OrchestrationMetadata done = await WaitAsync(client, instanceId);
    return done.ReadOutputAs<T>()!;
}

static async Task<OrchestrationMetadata> WaitAsync(DurableTaskClient client, string instanceId, TimeSpan? timeout = null)
{
    using var cts = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(60));
    OrchestrationMetadata done = await client.WaitForInstanceCompletionAsync(instanceId, getInputsAndOutputs: true, cts.Token);
    if (done.RuntimeStatus != OrchestrationRuntimeStatus.Completed)
        throw new InvalidOperationException($"{instanceId} ended as {done.RuntimeStatus}: {done.FailureDetails?.ErrorMessage}");
    return done;
}

public sealed record Approval(bool Approved, string By, string Comment);

public partial class Program
{
    private static int currentWorker;
}
