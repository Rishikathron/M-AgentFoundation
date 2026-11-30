# Phase 3 - 02: Agentic RAG with Qdrant

Part of the [MAF learning path](../../README.md).

## What changes from classic RAG?

Classic RAG retrieves context before every model invocation. Agentic RAG exposes
retrieval as a tool: the model decides whether to search, which source to use,
and what query to submit.

Both approaches here use **real Qdrant queries and Ollama embeddings**, not
in-memory keyword counting. The infrastructure configuration is the same as
[lesson 01](../01-RAG-VectorSearch/README.md): Qdrant gRPC on `localhost:6334`,
Ollama on `localhost:11434`, `all-minilm:l6-v2`, 384 dimensions. Chat continues
to use the starter's configured model.

## Read the code

[Program.cs](./Program.cs) contains:

1. **Ingestion:** batch-upsert product and HR chunks with stable ids into
   `maf_learning_agentic_<embedding fingerprint>`.
2. **On-demand provider:** `TextSearchProvider` with
   `SearchTime = OnDemandFunctionCalling`. Small talk may skip retrieval.
3. **Multiple sources:** `SearchProducts` and `SearchHrPolicies` are async
   `AIFunction` tools. They pass cancellation through embedding generation and
   the Qdrant query. Qdrant applies the `source` filter before returning results.
4. **Verification mode:** confirm actual database results without spending a
   remote chat-model request.

The source filter is supplied by each trusted tool, not chosen freely by a model
argument. This illustrates category routing; authenticated user/tenant access
control is a separate production requirement.

## Run

Start Qdrant and Ollama, then from the MAF workspace root:

```powershell
dotnet run --project "Phase - 3 (Knowledge Layer)\02-AgenticRAG"

# Verify real retrieval and invoke the registered async AIFunction without a model:
dotnet run --project "Phase - 3 (Knowledge Layer)\02-AgenticRAG" -- --verify-retrieval
```

Verification checks product and HR retrieval from a fresh database client, source
filtering, duplicate-free repeat ingestion, and the async tool's returned document.
Failures result in a nonzero exit code. No separate test project is required.

## Important boundaries

- The documents are sample business data; the embedding and database calls are real.
- The database collection survives application exit. No existing SK collection
  is deleted or modified.
- A database/embedding failure is an error, not a successful empty fallback.
  An empty result for a valid query/filter is legitimate.
- Tools are model-selected: a particular tool call is not guaranteed by a prompt.
- Ranking is semantic top-k, not a relevance guarantee. Production work also
  requires evaluation, threshold tuning, access control, and possibly hybrid
  search/reranking.
- The shared disk cache may replay chat responses. Local embeddings and Qdrant
  queries are not served from it; use `MAF_NO_CACHE=1` for fresh chat runs.
