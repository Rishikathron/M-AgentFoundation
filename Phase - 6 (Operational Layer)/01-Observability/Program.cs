// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 6 · 01 — OBSERVABILITY (OpenTelemetry traces + metrics)                 ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    AppContext.SetSwitch("Microsoft.SemanticKernel.Experimental.GenAI...")     ║
// ║    + TracerProvider.AddSource("Microsoft.SemanticKernel*").                   ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF — opt-in middleware, OpenTelemetry GenAI conventions:    ║
// ║    agent.AsBuilder().UseOpenTelemetry(sourceName)       → invoke_agent span   ║
// ║    chatClient.AsBuilder().UseOpenTelemetry(sourceName)  → chat span + tokens  ║
// ║    (tools get execute_tool spans automatically)                               ║
// ║    EnableSensitiveData = true  → prompts/responses recorded (DEV ONLY!)       ║
// ║    Export anywhere: console, OTLP → Aspire Dashboard, Azure Monitor, Jaeger.  ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Trace tree of one agent run with a tool call                            ║
// ║    2. GenAI metrics (token usage, operation duration) via a MeterListener     ║
// ║    Tip: set MAF_OTEL_CONSOLE=1 to also see the raw OpenTelemetry console dump. ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenTelemetry;
using OpenTelemetry.Trace;

Ui.Title("Phase 6 · 01 — Observability");

const string SourceName = "MafLearning";
var appSource = new ActivitySource("MafLearning.App");   // your own business spans

// ── 1. Collect metrics (in production: MeterProvider + OTLP exporter) ────────────────────
var metrics = new List<string>();
using var meterListener = new MeterListener
{
    InstrumentPublished = (instrument, listener) =>
    {
        if (instrument.Meter.Name == SourceName) listener.EnableMeasurementEvents(instrument);
    },
};
meterListener.SetMeasurementEventCallback<int>((inst, value, tags, _) => metrics.Add(Describe(inst, value, tags)));
meterListener.SetMeasurementEventCallback<long>((inst, value, tags, _) => metrics.Add(Describe(inst, value, tags)));
meterListener.SetMeasurementEventCallback<double>((inst, value, tags, _) => metrics.Add(Describe(inst, value, tags)));
meterListener.Start();

// ── 2. Collect traces ───────────────────────────────────────────────────────────────────
var spans = new SpanCollector();
TracerProviderBuilder tracing = Sdk.CreateTracerProviderBuilder()
    .AddSource(SourceName, "MafLearning.App")
    .AddProcessor(spans);
if (Environment.GetEnvironmentVariable("MAF_OTEL_CONSOLE") == "1") tracing.AddConsoleExporter();
using TracerProvider tracerProvider = tracing.Build();

// ── 3. Instrument the chat client AND the agent ─────────────────────────────────────────
IChatClient chatClient = AIClients.CreateChatClient()
    .AsBuilder()
    .UseOpenTelemetry(sourceName: SourceName, configure: c => c.EnableSensitiveData = true)
    .Build();

AIAgent agent = chatClient
    .AsAIAgent(name: "StockBot", instructions: "Use GetStockPrice to answer. One sentence.",
               tools: [AIFunctionFactory.Create(Market.GetStockPrice)])
    .AsBuilder()
    .UseOpenTelemetry(SourceName, a => a.EnableSensitiveData = true)
    .Build();

await Ui.RunDemosAsync(
    ("Demo 1: Trace tree of one agent run", TracesAsync),
    ("Demo 2: GenAI metrics", MetricsAsync));

async Task TracesAsync()
{
    using (Activity? root = appSource.StartActivity("HandleCustomerRequest"))
    {
        root?.SetTag("customer.id", "C-1001");
        const string question = "What is the current price of MSFT?";
        Ui.User(question);
        AgentResponse response = await agent.RunAsync(question);
        Ui.Agent(agent.Name!, response.Text);
    }
    tracerProvider.ForceFlush();
    spans.PrintTree();
}

Task MetricsAsync()
{
    meterListener.RecordObservableInstruments();
    if (metrics.Count == 0) Ui.Warn("No metrics recorded.");
    foreach (string m in metrics) Ui.Info(m);
    return Task.CompletedTask;
}

static string Describe(Instrument instrument, object value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
{
    string tagText = string.Join(", ", tags.ToArray().Where(t => t.Key is "gen_ai.token.type" or "gen_ai.operation.name").Select(t => $"{t.Key}={t.Value}"));
    return $"{instrument.Name,-36} {value,10} {instrument.Unit,-6} {tagText}";
}

public static class Market
{
    [Description("Gets the current stock price for a ticker symbol.")]
    public static string GetStockPrice([Description("Ticker, e.g. MSFT")] string ticker) => $"{ticker.ToUpperInvariant()}: 415.20 USD";
}

/// <summary>Collects finished spans and prints them as an indented tree.</summary>
public sealed class SpanCollector : BaseProcessor<Activity>
{
    private readonly List<Activity> _finished = [];

    public override void OnEnd(Activity activity) { lock (_finished) _finished.Add(activity); }

    public void PrintTree()
    {
        var byId = _finished.ToDictionary(a => a.SpanId);
        int Depth(Activity a) => a.ParentSpanId != default && byId.TryGetValue(a.ParentSpanId, out var p) ? 1 + Depth(p) : 0;

        Console.WriteLine();
        Console.WriteLine($"   TRACE {_finished.FirstOrDefault()?.TraceId}");
        foreach (Activity a in _finished.OrderBy(a => a.StartTimeUtc))
        {
            string interesting = string.Join("  ", a.Tags
                .Where(t => t.Key is "gen_ai.request.model" or "gen_ai.usage.input_tokens" or "gen_ai.usage.output_tokens"
                                   or "gen_ai.tool.name" or "gen_ai.agent.name" or "customer.id")
                .Select(t => $"{t.Key.Replace("gen_ai.", "")}={t.Value}"));
            Console.ForegroundColor = ConsoleColor.DarkCyan;
            Console.WriteLine($"   {new string(' ', Depth(a) * 3)}└─ {a.DisplayName}  ({a.Duration.TotalMilliseconds:F0} ms)  {interesting}");
            Console.ResetColor();
        }
        Ui.Info("Sensitive data is enabled → prompts/responses are on the spans as 'gen_ai.input.messages' / 'gen_ai.output.messages'.");
    }
}
