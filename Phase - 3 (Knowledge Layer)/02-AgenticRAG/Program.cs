// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 3 · 02 — AGENTIC RAG (the agent decides when and where to search)       ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    Exposing a TextSearch as a plugin (CreateWithGetTextSearchResults) and     ║
// ║    letting FunctionChoiceBehavior.Auto() call it.                             ║
// ║                                                                              ║
// ║  CLASSIC RAG vs AGENTIC RAG                                                   ║
// ║    Classic  : search ALWAYS runs before the model (Phase 3 · 01).            ║
// ║    Agentic  : search is a TOOL. The model decides whether to search, which    ║
// ║               source to search, and can rewrite the query or search twice.    ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    • TextSearchProvider with SearchTime = OnDemandFunctionCalling exposes     ║
// ║      the search as a function tool automatically.                            ║
// ║    • Or simply give the agent your own search tools (multi-source routing).   ║
// ║    • Both sources use asynchronous Qdrant queries with source filters.     ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. TextSearchProvider in on-demand mode: a small-talk question → no search ║
// ║    2. Multi-source: the agent picks the right knowledge source by itself      ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using System.Text.Json;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 3 · 02 — Agentic RAG");

if (args.Length > 1 || args.Length == 1 && args[0] != "--verify-retrieval")
{
    Console.Error.WriteLine("Usage: AgenticRag [--verify-retrieval]");
    Environment.ExitCode = 1;
    return;
}

RetrievalSettings settings = RetrievalSettings.Load();
using var store = new QdrantKnowledgeStore(settings, "agentic");
Ui.Info($"Qdrant: {settings.QdrantEndpoint} | collection: {store.CollectionName}");
int searches = 0;

if (args.Length == 1)
{
    await Ui.RunDemosAsync(
        ("Ingestion: persist product and HR documents in Qdrant", IngestAsync),
        ("Verification: source-filtered retrieval through a fresh client", VerifyRetrievalAsync));
}
else
{
    await Ui.RunDemosAsync(
        ("Ingestion: persist product and HR documents in Qdrant", IngestAsync),
        ("Demo 1: On-demand search — the agent may skip it", OnDemandAsync),
        ("Demo 2: Multiple knowledge sources as async tools", MultiSourceAsync));
}

async Task IngestAsync()
{
    await store.EnsureCollectionAsync();
    await store.UpsertAsync([.. KnowledgeBase.Products, .. KnowledgeBase.HrPolicies]);
    Ui.Info($"Persisted chunks: {await store.CountAsync()}");
}

async Task OnDemandAsync()
{
    async Task<IEnumerable<TextSearchProvider.TextSearchResult>> Search(string query, CancellationToken ct)
    {
        searches++;
        Ui.Info($"   [Qdrant search] \"{query}\"");
        var hits = await store.SearchAsync(query, "products", top: 2, cancellationToken: ct);
        return hits.Select(h => new TextSearchProvider.TextSearchResult
        {
            SourceName = h.Document.Title, SourceLink = h.Document.Link, Text = h.Document.Text
        });
    }

    var provider = new TextSearchProvider(Search, new TextSearchProviderOptions
    {
        SearchTime = TextSearchProviderOptions.TextSearchBehavior.OnDemandFunctionCalling,
        FunctionToolName = "SearchProductDocs",
        FunctionToolDescription = "Searches Contoso product documentation. Use only for product questions.",
    }, null);

    AIAgent agent = AIClients.CreateChatClient().AsAIAgent(new ChatClientAgentOptions
    {
        Name = "ProductHelper",
        ChatOptions = new ChatOptions { Instructions = "You help with Contoso products. Only search when the user asks about products. One sentence answers." },
        AIContextProviders = [provider],
    });

    searches = 0;
    const string chat = "Hi there, how are you today?";
    Ui.User(chat);
    Ui.Agent(agent.Name!, (await agent.RunAsync(chat)).Text);
    Ui.Info($"Searches performed: {searches} (classic RAG would always search — wasted latency & tokens)");
}

async Task MultiSourceAsync()
{
    AIAgent agent = AIClients.CreateChatClient().AsAIAgent(
        name: "CompanyAssistant",
        instructions: "Answer using the tools. Choose the right source: products vs HR policies. " +
                      "Answer in at most two sentences and name the document you used.",
        tools: [AIFunctionFactory.Create(SearchProducts, name: "SearchProducts"), AIFunctionFactory.Create(SearchHrPolicies, name: "SearchHrPolicies")]);

    const string question = "What is the battery life of the Contoso X200 headphones?";
    Ui.User(question);
    AgentResponse response = await agent.RunAsync(question);
    Ui.ToolTrace(response.Messages);
    Ui.Agent(agent.Name!, response.Text);

    string? used = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().FirstOrDefault()?.Name;
    if (used == nameof(SearchProducts)) Ui.Info("✔ The agent routed the question to the product source.");
    else Ui.Warn($"The agent used: {used ?? "no tool"}");
}

[Description("Searches Contoso product documentation (specs, warranty, features).")]
async Task<string> SearchProducts([Description("Search question")] string query, CancellationToken cancellationToken) =>
    KnowledgeBase.Format(await store.SearchAsync(query, "products", top: 2, cancellationToken: cancellationToken));

[Description("Searches Contoso HR policies (leave, remote work, benefits).")]
async Task<string> SearchHrPolicies([Description("Search question")] string query, CancellationToken cancellationToken) =>
    KnowledgeBase.Format(await store.SearchAsync(query, "hr", top: 2, cancellationToken: cancellationToken));

async Task VerifyRetrievalAsync()
{
    ulong before = await store.CountAsync();
    await store.UpsertAsync([.. KnowledgeBase.Products, .. KnowledgeBase.HrPolicies]);
    if (await store.CountAsync() != before)
        throw new InvalidOperationException("Repeated ingestion created duplicate documents.");

    using var reopened = new QdrantKnowledgeStore(settings, "agentic");
    var products = await reopened.SearchAsync("battery life of the X200 headphones", "products", top: 1);
    var policies = await reopened.SearchAsync("How many days can I work from home?", "hr", top: 1);
    if (products.Count != 1 || products[0].Document.Id != "x200" || products.Any(p => p.Document.Source != "products"))
        throw new InvalidOperationException("Product retrieval did not return the expected product.");
    if (policies.Count != 1 || policies[0].Document.Id != "remote-work" || policies.Any(p => p.Document.Source != "hr"))
        throw new InvalidOperationException("HR retrieval did not return the expected policy.");
    if ((await reopened.SearchAsync("battery life", "missing-source")).Count != 0)
        throw new InvalidOperationException("Qdrant did not enforce the source filter.");

    AIFunction tool = AIFunctionFactory.Create(SearchProducts, name: "SearchProducts");
    object? result = await tool.InvokeAsync(new AIFunctionArguments { ["query"] = "X200 battery life" });
    string? toolResult = result is JsonElement element ? element.GetString() : result as string;
    if (toolResult is null || !toolResult.Contains("40 hours", StringComparison.Ordinal))
        throw new InvalidOperationException("The async product tool did not return the retrieved document.");
    Ui.Info("PASS: persistent product/HR retrieval, source filters, stable ids, and async tool output.");
}

public static class KnowledgeBase
{
    public static readonly KnowledgeDocument[] Products =
    [
        new("x200", "products", "X200 Headphones", "https://contoso.example/products/x200", "Contoso X200 wireless headphones have 40 hours of battery life, active noise cancellation and USB-C fast charging (10 minutes = 5 hours)."),
        new("z5", "products", "Z5 Laptop", "https://contoso.example/products/z5", "Contoso Z5 laptop: 14-inch display, 32 GB RAM, 18 hours battery life, 2-year warranty."),
        new("warranty", "products", "Warranty", "https://contoso.example/products/warranty", "All Contoso products include a 1-year warranty unless stated otherwise. Extended warranty is available for 49 USD."),
    ];

    public static readonly KnowledgeDocument[] HrPolicies =
    [
        new("leave", "hr", "Leave Policy", "https://contoso.example/hr/leave", "Full-time employees receive 24 days of paid annual leave."),
        new("remote-work", "hr", "Remote Work Policy", "https://contoso.example/hr/remote", "Employees may work from home up to three days per week."),
    ];

    public static string Format(IReadOnlyList<KnowledgeHit> hits) =>
        hits.Count > 0
            ? string.Join("\n", hits.Select(h => $"[{h.Document.Title}] ({h.Document.Link}) {h.Document.Text}"))
            : "No matching documents.";
}
