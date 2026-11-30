// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 3 · 01 — RAG WITH VECTOR SEARCH                                         ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    ITextEmbeddingGenerationService, VectorStore collections, TextSearch +     ║
// ║    a {{search}} call in the prompt template.                                  ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    • Embeddings: IEmbeddingGenerator<string, Embedding<float>> (M.E.AI).      ║
// ║    • Retrieval is plugged in as a context provider: TextSearchProvider.        ║
// ║        SearchTime = BeforeAIInvoke → search runs automatically before every   ║
// ║        model call and the results are injected as context + citations.       ║
// ║    • Qdrant stores vectors and performs filtered top-k search server-side.  ║
// ║      Ollama embeddings and Qdrant settings match the SK Qdrant lesson.      ║
// ║                                                                              ║
// ║  PIPELINE   chunk → Ollama → Qdrant │ query → Ollama → Qdrant → prompt      ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Chunking a document (no model call)                                     ║
// ║    2. Embedding the knowledge base (1 batched embedding call)                 ║
// ║    3. Semantic search in the persistent Qdrant collection                   ║
// ║    4. Agent + TextSearchProvider → grounded answer with citations            ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 3 · 01 — RAG with vector search");

if (args.Length > 1 || args.Length == 1 && args[0] != "--verify-retrieval")
{
    Console.Error.WriteLine("Usage: RagVectorSearch [--verify-retrieval]");
    Environment.ExitCode = 1;
    return;
}

RetrievalSettings settings = RetrievalSettings.Load();
using var index = new QdrantKnowledgeStore(settings, "handbook");
Ui.Info($"Qdrant: {settings.QdrantEndpoint} | collection: {index.CollectionName}");
Ui.Info($"Local embeddings: {settings.EmbeddingModel} ({settings.Dimensions} dimensions)");

await Ui.RunDemosAsync(
    ("Demo 1: Chunking", ChunkingAsync),
    ("Demo 2: Embed and upsert the knowledge base into Qdrant", IngestAsync),
    ("Demo 3: Server-side semantic search in Qdrant", SearchAsync),
    args.Length == 1
        ? ("Verification: persistence, idempotent upsert, source filtering", VerifyRetrievalAsync)
        : ("Demo 4: Agent with TextSearchProvider (automatic RAG)", AgentRagAsync));

Task ChunkingAsync()
{
    // Real documents are too long for one embedding → split into overlapping chunks.
    string longText = string.Join(" ", Handbook.Documents.Select(d => d.Text));
    List<string> chunks = TextChunker.Split(longText, maxChars: 220, overlapSentences: 1);
    Ui.Info($"{longText.Length} characters → {chunks.Count} chunks (target 220 chars, 1 sentence overlap)");
    foreach (var c in chunks.Take(3)) Ui.Info($"   • {c}");
    Ui.Info("Overlap keeps context that would otherwise be cut at a chunk boundary.");
    return Task.CompletedTask;
}

async Task IngestAsync()
{
    // Each short section is a chunk. Stable ids make ingestion repeatable without deleting a collection.
    await index.EnsureCollectionAsync();
    await index.UpsertAsync(Handbook.Documents);
    Ui.Info($"Qdrant contains {await index.CountAsync()} chunks. Vector size = {index.Dimensions} floats.");
}

async Task SearchAsync()
{
    const string query = "How many days can I work from home?";
    Ui.User(query);
    foreach (var (doc, score) in await index.SearchAsync(query, source: "handbook", top: 3))
        Ui.Info($"   {score:F3}  {doc.Title}");
    Ui.Info("Notice: the best match shares MEANING with the query, not necessarily the same words.");
}

async Task AgentRagAsync()
{
    // The search function that TextSearchProvider calls before every model invocation.
    async Task<IEnumerable<TextSearchProvider.TextSearchResult>> SearchHandbook(string query, CancellationToken ct)
    {
        var hits = await index.SearchAsync(query, source: "handbook", top: 2, cancellationToken: ct);
        foreach (var (doc, score) in hits) Ui.Info($"   [Qdrant {score:F3}] {doc.Title}");
        return hits.Select(h => new TextSearchProvider.TextSearchResult
        {
            SourceName = h.Document.Title,
            SourceLink = h.Document.Link,
            Text = h.Document.Text,
        });
    }

    var ragProvider = new TextSearchProvider(SearchHandbook, new TextSearchProviderOptions
    {
        SearchTime = TextSearchProviderOptions.TextSearchBehavior.BeforeAIInvoke,
        CitationsPrompt = "Cite the source name in square brackets after the fact you use.",
    }, null);

    AIAgent agent = AIClients.CreateChatClient().AsAIAgent(new ChatClientAgentOptions
    {
        Name = "HRAssistant",
        ChatOptions = new ChatOptions
        {
            Instructions = "You answer employee questions ONLY from the provided handbook context. " +
                           "If the answer is not in the context, say you don't know. Max 3 sentences.",
        },
        AIContextProviders = [ragProvider],
    });

    const string question = "How many days can I work remotely, and what's the learning budget?";
    Ui.User(question);
    AgentResponse response = await agent.RunAsync(question);
    Ui.Agent(agent.Name!, response.Text);
}

async Task VerifyRetrievalAsync()
{
    ulong before = await index.CountAsync();
    await index.UpsertAsync(Handbook.Documents);
    if (await index.CountAsync() != before)
        throw new InvalidOperationException("Re-ingesting existing document ids created duplicates.");

    // A fresh client reads the persisted collection, not an application-side vector list.
    using var reopened = new QdrantKnowledgeStore(settings, "handbook");
    var hits = await reopened.SearchAsync("How many days can I work from home?", "handbook", top: 1);
    if (hits.Count != 1 || hits[0].Document.Id != "remote-work")
        throw new InvalidOperationException("Qdrant did not retrieve the expected remote-work policy.");
    if ((await reopened.SearchAsync("remote work", "missing-source")).Count != 0)
        throw new InvalidOperationException("The source filter returned another source's documents.");

    using var mismatched = new QdrantKnowledgeStore(settings with { Dimensions = settings.Dimensions + 1 }, "handbook");
    try
    {
        await mismatched.UpsertAsync([Handbook.Documents[0]]);
        throw new InvalidOperationException("An incompatible embedding dimension was accepted.");
    }
    catch (InvalidOperationException exception) when (exception.Message.StartsWith("Expected ", StringComparison.Ordinal))
    {
        Ui.Info("PASS: mismatched embedding dimensions are rejected before writing to Qdrant.");
    }
    Ui.Info("PASS: real Ollama embeddings, Qdrant ranking, persistent reads, stable ids, and source filtering.");
}

// ── Sample documents, not a sample search engine ──────────────────────────────────────
public static class Handbook
{
    public static readonly KnowledgeDocument[] Documents =
    [
        new("remote-work", "handbook", "Remote Work Policy", "https://contoso.example/hr/remote",
            "Employees may work from home up to three days per week. Core collaboration hours are 10am to 3pm. Fully remote arrangements need director approval."),
        new("leave", "handbook", "Leave Policy", "https://contoso.example/hr/leave",
            "Full-time employees receive 24 days of paid annual leave. Unused leave up to 5 days can be carried over to the next year. Sick leave is separate and unlimited with a doctor's note."),
        new("learning", "handbook", "Learning & Development", "https://contoso.example/hr/learning",
            "Every employee has an annual learning budget of 1500 USD for courses, books and conferences. Certifications related to your role are fully reimbursed."),
        new("expenses", "handbook", "Expense Policy", "https://contoso.example/finance/expenses",
            "Submit expenses within 30 days with receipts. Meals while travelling are covered up to 60 USD per day. Business class is allowed only for flights over 8 hours."),
        new("security", "handbook", "IT Security", "https://contoso.example/it/security",
            "Use the company VPN on public networks. Passwords must be at least 14 characters and are rotated every 180 days. Report phishing to security@contoso.example."),
        new("parental-leave", "handbook", "Parental Leave", "https://contoso.example/hr/parental",
            "Primary caregivers receive 26 weeks of paid parental leave; secondary caregivers receive 8 weeks. Leave can be taken within the first year."),
    ];
}

// ── Sentence-based chunker with overlap ───────────────────────────────────────────────
public static class TextChunker
{
    public static List<string> Split(string text, int maxChars, int overlapSentences)
    {
        string[] sentences = text.Split(". ", StringSplitOptions.RemoveEmptyEntries)
                                 .Select(s => s.TrimEnd('.') + ".").ToArray();
        var chunks = new List<string>();
        var current = new List<string>();

        foreach (string sentence in sentences)
        {
            if (current.Count > 0 && string.Join(" ", current).Length + sentence.Length > maxChars)
            {
                chunks.Add(string.Join(" ", current));
                current = current.TakeLast(overlapSentences).ToList();   // carry the overlap forward
            }
            current.Add(sentence);
        }
        if (current.Count > 0) chunks.Add(string.Join(" ", current));
        return chunks;
    }
}
