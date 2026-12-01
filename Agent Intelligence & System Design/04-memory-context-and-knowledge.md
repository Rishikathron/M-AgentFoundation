# 4. Memory, context, and knowledge

## Idea

Conversation history preserves what happened in a session. Long-term memory stores selected user facts across sessions. Retrieval supplies relevant external knowledge for a particular request. These are different sources with different lifetimes, privacy risks, and update rules.

## Diagram

```text
current request
  ├─ session history ── recent conversation
  ├─ profile memory ── selected durable facts
  └─ retrieval ─────── relevant documents + citations
             ↓
       bounded agent context
```

## Where it appears

- [P2 · Chat History Management](../Phase%20-%202%20(Engineering%20Layer)/03-ChatHistoryManagement/README.md)
- [P2 · Memory Context Providers](../Phase%20-%202%20(Engineering%20Layer)/04-MemoryContextProviders/README.md)
- [Phase 3 · Knowledge Layer](../Phase%20-%203%20(Knowledge%20Layer)/01-RAG-VectorSearch/README.md)

## Failure scenario

Old or incorrectly extracted memory is injected as fact and biases future answers. Retrieved text can be stale or malicious. A larger context window does not automatically make context relevant or trustworthy.

## Trade-offs

Keeping everything is simple but costly and noisy. Summarization saves tokens but can lose detail. Long-term memory improves continuity but needs consent, provenance, correction, tenant isolation, and deletion. Retrieval grounds answers but depends on data quality and search relevance.

## Experiment

Run P2·04 once with the regex baseline and once with `--llm-memory`, using equivalent statements with different wording. Inspect the stored facts and the new-session answer. Check whether the extractor invents or over-retains a fact; treat this as a quality experiment, not evidence that the extraction is production-safe.

## Interview questions

- **How are chat history, memory, and RAG different?** Explain their scope, persistence, and source of truth.
- **How do you prevent memory from becoming unsafe instructions?** Treat it as untrusted data, constrain what is stored, validate it, and keep policy outside the prompt.
- **How would you handle deletion?** Delete from the primary store and derived indexes/caches, and verify retention behavior.
