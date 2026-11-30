# Phase 3 - 01: RAG with Qdrant

Part of the [MAF learning path](../../README.md).

## What this lesson teaches

```text
Ingestion: sample handbook sections -> Ollama embeddings -> Qdrant upsert
Retrieval: question -> Ollama embedding -> Qdrant filtered top-k query
Answer:    TextSearchProvider -> retrieved context + citations -> agent
```

In SK you used a vector store and a search plugin. In MAF the retrieval function
is supplied to `TextSearchProvider` with `SearchTime = BeforeAIInvoke`. It runs
before the agent asks the chat model for an answer.

Read [Program.cs](./Program.cs) for the numbered steps, then
[QdrantKnowledgeStore.cs](../../Shared/MafLearning.Shared/QdrantKnowledgeStore.cs)
for the database operations:

1. Demonstrate sentence-based chunking. The character target is approximate;
   a production document pipeline should use document-aware/token-aware splitting.
2. Embed short handbook sections with real Ollama embeddings and batch-upsert
   them into a persistent Qdrant collection.
3. Ask Qdrant to rank and filter results. **No application-side cosine loop.**
4. Pass the retrieved text and citation metadata to the agent.

Qdrant still uses cosine distance internally; that is a valid production metric.
The change is that storage, filtering, indexing, and ranking belong to the database.
Small collections may be scanned by Qdrant until its indexing threshold is reached.

## Configuration and prerequisites

The local infrastructure settings match the SK
`RAG-Hybrid(qdrant DB)/RAG-Hybrid-Qdrant/Program.cs`:

| Component | Setting |
|---|---|
| Qdrant gRPC | `http://localhost:6334` |
| Qdrant REST/dashboard | `http://localhost:6333/dashboard` |
| Ollama | `http://localhost:11434` |
| Embedding model | `all-minilm:l6-v2` |
| Vector dimensions | `384` |

Start your existing Qdrant service and Ollama before running. The embedding model
must already be installed in Ollama. These values live in
[retrievalsettings.json](../../Shared/MafLearning.Shared/retrievalsettings.json).
Environment variables override the file:

```powershell
$env:Qdrant__Endpoint = "http://localhost:6334"
$env:RetrievalEmbeddings__Endpoint = "http://localhost:11434"
$env:RetrievalEmbeddings__Model = "all-minilm:l6-v2"
$env:RetrievalEmbeddings__Dimensions = "384"
```

For a protected Qdrant server, use HTTPS and supply `Qdrant__ApiKey` through the
environment, never source control. HTTP is allowed only for loopback endpoints.
The chat model/key still come from the starter configuration.
`AI:EmbeddingModel` is not used by this lesson.

## Run and verify

From the MAF workspace root:

```powershell
dotnet run --project "Phase - 3 (Knowledge Layer)\01-RAG-VectorSearch"

# Real Qdrant + Ollama verification, without calling the remote chat model:
dotnet run --project "Phase - 3 (Knowledge Layer)\01-RAG-VectorSearch" -- --verify-retrieval
```

Verification checks repeat ingestion, persistence through a new client, the
expected highest-ranked remote-work policy, and an empty result for an unknown
source. Failures produce a nonzero exit code. This is built into the lesson,
not a separate test project.

## Data lifecycle and boundaries

- Collections are named `maf_learning_handbook_<embedding fingerprint>`.
  The agentic lesson has a different collection; existing SK collections are untouched.
- Stable ids update chunks instead of inserting duplicates. Existing collections
  are validated, never automatically deleted/recreated.
- Different embedding models/dimensions use separate collection names. Use a new
  prefix when changing embedding revisions or ingestion schema.
- The `source` payload is indexed and filtered in Qdrant. It is a category filter,
  **not** an authorization system.
- Unavailable databases, invalid vectors, and incompatible schemas fail explicitly.
  There is no fallback to an in-memory search.
- The sample sections are deliberately short and are re-embedded on each run.
  A deployed ingestion service should handle incremental updates, removed chunks,
  access-control metadata, and retrieval-quality evaluation.
- `.maf-cache` can replay chat answers; Qdrant retrieval and local embedding calls
  are real on every run. Use `MAF_NO_CACHE=1` when checking fresh chat answers.
