// ╔══════════════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 6 · 05 — DEVUI & DEBUGGING AGENTS                                              ║
// ╠══════════════════════════════════════════════════════════════════════════════════════╣
// ║  "Why did the agent say THAT?" To answer it, you need to see:                         ║
// ║     what the model received · what is stored in the conversation · which tools ran   ║
// ║     (and how they failed) · how a workflow executed · all of it in a UI.             ║
// ║                                                                                      ║
// ║  SK:   you turned on logging / used the Prompty or Aspire dashboard.                 ║
// ║  MAF:  DelegatingChatClient + session JSON + function middleware for code-level      ║
// ║        debugging, workflow events + WorkflowVisualizer, and DevUI: a browser app     ║
// ║        (AddDevUI / MapDevUI) to chat with agents, run workflows, inspect traces.     ║
// ║                                                                                      ║
// ║  Demos (easy → production):                                                          ║
// ║    1. Prompt inspection: print EXACTLY what each model request contains              ║
// ║    2. Conversation inspection: what a session stores (and what will be re-sent)      ║
// ║    3. Debugging a failing tool: capture args + exception, see what the model got     ║
// ║    4. Workflow execution trace: timeline of executor events + Mermaid graph          ║
// ║    5. DevUI: host agents + a workflow; inspect entities, graph, conversations (API)  ║
// ║                                                                                      ║
// ║  Modes:  (default) run demos offline with a fake model and exit                      ║
// ║          --serve   open DevUI at http://localhost:5400/devui (Ctrl+C to stop)        ║
// ║          --live    use the real model (works with both modes)                        ║
// ╚══════════════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.DevUI;
using Microsoft.Agents.AI.Hosting;
using Microsoft.Agents.AI.Workflows;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.AI;

bool live = args.Contains("--live");
bool serve = args.Contains("--serve");

if (serve)
{
    WebApplication devui = await DevUiHost.StartAsync(live, "http://localhost:5400");
    Ui.Info("DevUI running → http://localhost:5400/devui   (Ctrl+C to stop)");
    Ui.Info("Try: pick 'support' and ask \"Where is order 1042?\", or run the 'writer-editor' workflow.");
    await devui.WaitForShutdownAsync();
    return;
}

Ui.Title("Phase 6 · 05 — DevUI & Debugging Agents");
await Ui.RunDemosAsync(
    ("Demo 1: Prompt inspection — what the model really receives", PromptInspectionAsync),
    ("Demo 2: Conversation inspection — what the session stores", ConversationInspectionAsync),
    ("Demo 3: Debugging a failing tool", FailingToolAsync),
    ("Demo 4: Workflow execution trace + graph", WorkflowTraceAsync),
    ("Demo 5: DevUI — entities, workflow graph, conversations", DevUiAsync));

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEMO 1 — put a DelegatingChatClient UNDER the agent. It sees every model round trip,
//  including the system prompt, tool definitions and tool results the agent adds for you.
// ═══════════════════════════════════════════════════════════════════════════════════════
async Task PromptInspectionAsync()
{
    IChatClient inspected = Models.Chat(live).AsBuilder().Use(inner => new PromptInspector(inner)).Build();
    AIAgent agent = inspected.AsAIAgent(name: "support", instructions: Models.SupportInstructions, tools: [AIFunctionFactory.Create(SupportTools.GetOrderStatus)]);

    Ui.User("Where is order 1042?");
    AgentResponse response = await agent.RunAsync("Where is order 1042?");
    Ui.Agent("support", response.Text);
    Ui.Info("One question → 2 model requests: (1) model asks for the tool, (2) model reads the tool result.");
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEMO 2 — the session JSON is the ground truth of "what the agent remembers".
//  Everything in it is sent to the model again on the next turn (= tokens = cost).
// ═══════════════════════════════════════════════════════════════════════════════════════
async Task ConversationInspectionAsync()
{
    AIAgent agent = Models.Chat(live).AsAIAgent(name: "support", instructions: Models.SupportInstructions, tools: [AIFunctionFactory.Create(SupportTools.GetOrderStatus)]);
    AgentSession session = await agent.CreateSessionAsync();

    foreach (string q in new[] { "Hi, I'm Asha.", "Where is order 1042?", "Thanks!" })
    {
        Ui.User(q);
        Ui.Agent("support", (await agent.RunAsync(q, session)).Text);
    }

    JsonElement json = await agent.SerializeSessionAsync(session);
    JsonElement[] messages = SessionJson.FindMessages(json);
    Ui.Info($"Session JSON: {json.GetRawText().Length} chars, {messages.Length} stored messages:");
    foreach (JsonElement m in messages) Ui.Info("   " + SessionJson.Describe(m));
    Ui.Info("Tool calls/results are stored too. Long chats → use a reducer / summarizer (Phase 1 · 02).");
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEMO 3 — when a tool throws, the agent does NOT crash: the model gets an error string
//  and improvises. Great for users, terrible for debugging unless you log it yourself.
// ═══════════════════════════════════════════════════════════════════════════════════════
async Task FailingToolAsync()
{
    var log = new List<string>();
    AIAgent agent = Models.Chat(live)
        .AsAIAgent(name: "support", instructions: Models.SupportInstructions, tools: [AIFunctionFactory.Create(SupportTools.CheckStock)])
        .AsBuilder()
        .Use(async (AIAgent _, FunctionInvocationContext ctx, Func<FunctionInvocationContext, CancellationToken, ValueTask<object?>> next, CancellationToken ct) =>
        {
            var sw = Stopwatch.StartNew();
            string args = string.Join(", ", ctx.Arguments.Select(a => $"{a.Key}={a.Value}"));
            try
            {
                object? result = await next(ctx, ct);
                log.Add($"✔ {ctx.Function.Name}({args}) → {result} [{sw.ElapsedMilliseconds} ms]");
                return result;
            }
            catch (Exception ex)
            {
                log.Add($"✖ {ctx.Function.Name}({args}) threw {ex.GetType().Name}: {ex.Message} [{sw.ElapsedMilliseconds} ms]");
                throw;   // keep default behaviour: the model receives a generic error
            }
        })
        .Build();

    Ui.User("Is the blue kettle in stock?");
    AgentResponse response = await agent.RunAsync("Is the blue kettle in stock?");
    Ui.Agent("support", response.Text);

    string? modelSaw = response.Messages.SelectMany(m => m.Contents).OfType<FunctionResultContent>().FirstOrDefault()?.Result?.ToString();
    Ui.Info($"What the MODEL saw as tool result : \"{modelSaw}\"");
    foreach (string line in log) Ui.Warn($"What YOUR debug log captured       : {line}");
    Ui.Info("Details stay out of the prompt on purpose (they may leak secrets / stack traces).");
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEMO 4 — workflows emit events. Record them with timestamps → a readable timeline.
// ═══════════════════════════════════════════════════════════════════════════════════════
async Task WorkflowTraceAsync()
{
    Workflow workflow = Models.WriterEditorWorkflow(live);

    var sw = Stopwatch.StartNew();
    var steps = new Dictionary<string, (long Start, long End, int Invocations, int Chunks)>();   // insertion order = execution order
    await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, new List<ChatMessage> { new(ChatRole.User, "Write a tagline for a kettle.") });
    await run.TrySendMessageAsync(new TurnToken(emitEvents: true));
    await foreach (WorkflowEvent evt in run.WatchStreamAsync())
    {
        switch (evt)
        {
            case ExecutorInvokedEvent e:
                var s = steps.GetValueOrDefault(Short(e.ExecutorId), (sw.ElapsedMilliseconds, 0, 0, 0));
                steps[Short(e.ExecutorId)] = s with { Invocations = s.Invocations + 1 };
                break;
            case AgentResponseUpdateEvent u:
                steps[Short(u.ExecutorId)] = steps[Short(u.ExecutorId)] with { Chunks = steps[Short(u.ExecutorId)].Chunks + 1 };
                break;
            case ExecutorCompletedEvent e:
                steps[Short(e.ExecutorId)] = steps[Short(e.ExecutorId)] with { End = sw.ElapsedMilliseconds };
                break;
            case WorkflowOutputEvent o when o.Is(out List<ChatMessage>? messages):
                Ui.Agent("editor", messages!.Last().Text);
                break;
        }
    }

    Ui.Info("Execution timeline:");
    foreach (var (name, st) in steps)
        Ui.Info($"   {name,-15} {st.Start,5} → {st.End,5} ms   invoked {st.Invocations}x, {st.Chunks} streamed chunk(s)");
    Ui.Info("An agent executor is invoked once per incoming message: the chat messages, then the TurnToken that says \"go\".");

    Ui.Info("Workflow graph (paste into https://mermaid.live or a Markdown file):");
    string mermaid = System.Text.RegularExpressions.Regex.Replace(WorkflowVisualizer.ToMermaidString(workflow), "_[0-9a-f]{32}", "");
    foreach (string line in mermaid.Split('\n')) Console.WriteLine("      " + line.TrimEnd());

    static string Short(string executorId) => executorId.Split('_')[0];
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEMO 5 — DevUI. We start the same host as --serve, then call the endpoints the
//  browser UI uses, so you can see what DevUI shows without opening a browser.
// ═══════════════════════════════════════════════════════════════════════════════════════
async Task DevUiAsync()
{
    WebApplication app = await DevUiHost.StartAsync(live, "http://127.0.0.1:0");
    try
    {
        string url = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/');
        using var http = new HttpClient { BaseAddress = new Uri(url) };

        var page = await http.GetAsync("/devui/");
        Ui.Info($"GET /devui → {(int)page.StatusCode} {page.Content.Headers.ContentType?.MediaType} (the browser app)");

        // (a) Entity discovery: everything registered with AddAIAgent / AddWorkflow shows up.
        JsonElement entities = await http.GetFromJsonAsync<JsonElement>("/v1/entities");
        foreach (JsonElement e in entities.GetProperty("entities").EnumerateArray())
            Ui.Info($"   entity: {e.GetProperty("id").GetString(),-14} type={e.GetProperty("type").GetString()}");

        // (b) Workflow graph, as DevUI draws it.
        JsonElement info = await http.GetFromJsonAsync<JsonElement>("/v1/entities/writer-editor/info");
        string[] edges = [.. info.GetProperty("workflow_dump").GetProperty("edge_groups").EnumerateArray()
            .SelectMany(g => g.GetProperty("edges").EnumerateArray())
            .Select(x => $"{x.GetProperty("source_id").GetString()!.Split('_')[0]} → {x.GetProperty("target_id").GetString()!.Split('_')[0]}")];
        Ui.Info($"   writer-editor graph: {string.Join(" | ", edges)}");

        // (c) A conversation, exactly how DevUI chats: create it, then send responses that reference it.
        JsonElement conversation = await (await http.PostAsJsonAsync("/v1/conversations", new { })).Content.ReadFromJsonAsync<JsonElement>();
        string conversationId = conversation.GetProperty("id").GetString()!;
        foreach (string q in new[] { "Hi, I'm Asha.", "Where is order 1042?" })
        {
            Ui.User(q);
            var r = await http.PostAsJsonAsync("/v1/responses", new { input = q, conversation = conversationId, metadata = new { entity_id = "support" } });
            JsonElement body = await r.Content.ReadFromJsonAsync<JsonElement>();
            Ui.Agent("support", ResponsesJson.Text(body));
        }

        // (d) Conversation inspection over HTTP: the "messages" panel in DevUI.
        JsonElement items = await http.GetFromJsonAsync<JsonElement>($"/v1/conversations/{conversationId}/items?order=asc");
        Ui.Info("Stored conversation items (what DevUI lists):");
        foreach (JsonElement item in items.GetProperty("data").EnumerateArray())
            Ui.Info("   " + ResponsesJson.DescribeItem(item));

        // (e) Run the workflow the same way. Each agent's message comes back as its own output item.
        var wf = await http.PostAsJsonAsync("/v1/responses", new { input = "Write a tagline for a kettle.", metadata = new { entity_id = "writer-editor" } });
        string[] outputs = ResponsesJson.Messages(await wf.Content.ReadFromJsonAsync<JsonElement>());
        Ui.User("Write a tagline for a kettle.   (→ writer-editor workflow)");
        for (int i = 0; i < outputs.Length; i++) Ui.Agent(i == 0 ? "writer" : "editor", outputs[i]);

        Ui.Info("Open the real UI with:  dotnet run -- --serve   → http://localhost:5400/devui");
    }
    finally
    {
        await app.StopAsync();
        await app.DisposeAsync();
    }
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEVUI HOST — register agents/workflows once; DevUI discovers them automatically.
// ═══════════════════════════════════════════════════════════════════════════════════════
static class DevUiHost
{
    public static async Task<WebApplication> StartAsync(bool live, string url)
    {
        // DevUI is a DEVELOPMENT tool: only map it in Development (never in production).
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.WebHost.UseUrls(url);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        builder.Services.AddChatClient(Models.Chat(live));

        builder.AddAIAgent("support", Models.SupportInstructions)
               .WithAITool(AIFunctionFactory.Create(SupportTools.GetOrderStatus));
        builder.AddAIAgent("writer", Models.WriterInstructions);
        builder.AddAIAgent("editor", Models.EditorInstructions);
        builder.AddWorkflow("writer-editor", (sp, key) => AgentWorkflowBuilder.BuildSequential(key,
                   [sp.GetRequiredKeyedService<AIAgent>("writer"), sp.GetRequiredKeyedService<AIAgent>("editor")]))
               .AddAsAIAgent();

        builder.AddOpenAIResponses();       // DevUI sends chats through the Responses API
        builder.AddOpenAIConversations();   // ...and stores them as Conversations
        builder.AddDevUI();

        WebApplication app = builder.Build();
        app.MapOpenAIResponses();
        app.MapOpenAIConversations();
        if (app.Environment.IsDevelopment()) app.MapDevUI();

        await app.StartAsync();
        return app;
    }
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  DEBUGGING HELPERS
// ═══════════════════════════════════════════════════════════════════════════════════════

/// <summary>Prints every request that reaches the model: options, tools and all messages.</summary>
sealed class PromptInspector(IChatClient inner) : DelegatingChatClient(inner)
{
    private int _requests;

    public override Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Print(messages, options);
        return base.GetResponseAsync(messages, options, cancellationToken);
    }

    public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Print(messages, options);
        return base.GetStreamingResponseAsync(messages, options, cancellationToken);
    }

    private void Print(IEnumerable<ChatMessage> messages, ChatOptions? options)
    {
        Console.ForegroundColor = ConsoleColor.DarkCyan;
        Console.WriteLine($"   ┌─ model request #{++_requests}");
        if (options?.Instructions is { } instructions) Console.WriteLine($"   │ instructions: {instructions}");
        if (options?.Tools is { Count: > 0 } tools) Console.WriteLine($"   │ tools       : {string.Join(", ", tools.Select(t => t.Name))}");
        foreach (ChatMessage m in messages) Console.WriteLine($"   │ {m.Role,-9}: {Describe(m)}");
        Console.WriteLine("   └─");
        Console.ResetColor();
    }

    internal static string Describe(ChatMessage m) => string.Join(" ", m.Contents.Select(c => c switch
    {
        TextContent t => $"\"{t.Text}\"",
        FunctionCallContent call => $"[call {call.Name}({string.Join(", ", call.Arguments?.Select(a => $"{a.Key}={a.Value}") ?? [])})]",
        FunctionResultContent result => $"[result {result.Result}]",
        _ => $"[{c.GetType().Name}]",
    }));
}

static class SessionJson
{
    /// <summary>Finds the stored chat messages wherever the session JSON keeps them.</summary>
    public static JsonElement[] FindMessages(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Array && node.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("role", out _)))
            return [.. node.EnumerateArray()];
        IEnumerable<JsonElement> children = node.ValueKind switch
        {
            JsonValueKind.Object => node.EnumerateObject().Select(p => p.Value),
            JsonValueKind.Array => node.EnumerateArray(),
            _ => [],
        };
        foreach (JsonElement child in children)
            if (FindMessages(child) is { Length: > 0 } found) return found;
        return [];
    }

    public static string Describe(JsonElement message)
    {
        string role = message.GetProperty("role").GetString() ?? "?";
        var parts = message.TryGetProperty("contents", out JsonElement contents)
            ? contents.EnumerateArray().Select(c => c.TryGetProperty("$type", out JsonElement t) ? t.GetString() switch
            {
                "text" => $"\"{c.GetProperty("text").GetString()}\"",
                "functionCall" => $"[call {c.GetProperty("name").GetString()}]",
                "functionResult" => $"[result {c.GetProperty("result")}]",
                var other => $"[{other}]",
            } : "[?]")
            : [];
        return $"{role,-9}: {string.Join(" ", parts)}";
    }
}

static class ResponsesJson
{
    public static string Text(JsonElement response) => string.Join(" ", Messages(response));

    public static string[] Messages(JsonElement response) => [..
        response.GetProperty("output").EnumerateArray()
            .Where(i => i.GetProperty("type").GetString() == "message")
            .Select(i => string.Concat(i.GetProperty("content").EnumerateArray()
                .Where(c => c.TryGetProperty("text", out _))
                .Select(c => c.GetProperty("text").GetString())))];

    public static string DescribeItem(JsonElement item)
    {
        string type = item.GetProperty("type").GetString()!;
        return type switch
        {
            "message" => $"{item.GetProperty("role").GetString(),-9}: \"{string.Concat(item.GetProperty("content").EnumerateArray().Where(c => c.TryGetProperty("text", out _)).Select(c => c.GetProperty("text").GetString()))}\"",
            "function_call" => $"tool call: {item.GetProperty("name").GetString()}({item.GetProperty("arguments").GetString()})",
            "function_call_output" => $"tool out : {item.GetProperty("output")}",
            _ => type,
        };
    }
}

// ═══════════════════════════════════════════════════════════════════════════════════════
//  AGENTS, TOOLS AND THE OFFLINE MODEL
// ═══════════════════════════════════════════════════════════════════════════════════════
public static class SupportTools
{
    [Description("Gets the shipping status of an order.")]
    public static string GetOrderStatus([Description("The order number")] string orderId) =>
        orderId == "1042" ? "Shipped, arriving Thursday" : "Order not found";

    [Description("Checks warehouse stock for a product.")]
    public static int CheckStock([Description("Product name")] string product) =>
        throw new TimeoutException("Inventory service did not answer within 5 s (host inv-db-02, conn=pool-7)");
}

static class Models
{
    public const string SupportInstructions = "You are Contoso support. Use tools for orders and stock. Be brief.";
    public const string WriterInstructions = "You write one short product tagline.";
    public const string EditorInstructions = "You polish the tagline you receive. Reply with the final tagline only.";

    public static IChatClient Chat(bool live) => live ? AIClients.CreateChatClient() : Fake();

    public static Workflow WriterEditorWorkflow(bool live)
    {
        IChatClient chat = Chat(live);
        return AgentWorkflowBuilder.BuildSequential(
            chat.AsAIAgent(name: "writer", instructions: WriterInstructions),
            chat.AsAIAgent(name: "editor", instructions: EditorInstructions));
    }

    /// <summary>Offline stand-in that behaves like a small tool-using model.</summary>
    static IChatClient Fake() => new ScriptedChatClient((messages, options) =>
    {
        string instructions = options?.Instructions ?? "";
        if (ScriptedChatClient.LastToolResult(messages) is { } result)
            return result.Exception is not null || result.Result?.ToString()?.Contains("Error", StringComparison.OrdinalIgnoreCase) == true
                ? ScriptedChatClient.Reply("Sorry, I can't check stock right now. Please try again in a few minutes.", 60, 14)
                : ScriptedChatClient.Reply($"Your order is: {result.Result}.", 60, 8);

        string user = ScriptedChatClient.LastUserText(messages);
        if (instructions.StartsWith("You write")) return ScriptedChatClient.Reply("Boils fast, pours clean.", 30, 6);
        if (instructions.StartsWith("You polish")) return ScriptedChatClient.Reply("Boils fast. Pours clean. Every time.", 40, 8);
        if (user.Contains("order", StringComparison.OrdinalIgnoreCase))
            return ScriptedChatClient.CallTool("GetOrderStatus", new Dictionary<string, object?> { ["orderId"] = "1042" });
        if (user.Contains("stock", StringComparison.OrdinalIgnoreCase))
            return ScriptedChatClient.CallTool("CheckStock", new Dictionary<string, object?> { ["product"] = "blue kettle" });
        if (user.StartsWith("Thanks", StringComparison.OrdinalIgnoreCase)) return ScriptedChatClient.Reply("You're welcome!", 50, 4);
        return ScriptedChatClient.Reply("Hello! How can I help?", 40, 6);
    });
}
