# PHASE 6 · 09 — Caching LLM responses

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

## What this lesson teaches

| Demo | Cache | How |
|---|---|---|
| 1 | Exact match, in memory | `chatClient.AsBuilder().UseDistributedCache(cache)` |
| 2 | What the key contains | All messages + `ChatOptions` (instructions, model, tools…). Different wording = miss |
| 3 | Shared **Redis** cache + TTL | `RedisCache` (StackExchange.Redis) used by two app instances, with a TTL wrapper |
| 4 | Safe caching | Subclass `DistributedCachingChatClient`: add the tenant via `GetCacheKey`, skip tool calls via `EnableCaching` |
| 5 | **Semantic** cache | Ollama embeddings + Qdrant nearest neighbour, with a similarity threshold and a scope filter |

## Provider prompt caching (no code needed)

OpenAI, Azure OpenAI and Anthropic cache long **prompt prefixes** on their side (typically ≥1024 tokens). Cached input tokens are cheaper and faster. To benefit:

- Put static content (instructions, tool definitions, reference docs) **first** and the changing user content last.
- Check `UsageDetails.CachedInputTokenCount` to see how many input tokens were served from the provider cache.

## Production notes

- Never share cache entries across tenants/users when answers depend on their data.
- Don't cache tool-calling or time-sensitive requests.
- A semantic cache trades accuracy for cost. Demo 5 shows a false hit ("change" vs "reset" password).
- Invalidate caches when the prompt, model or knowledge base changes (put a version in the key prefix).
- The workspace's `.maf-cache` folder (`Shared/FileResponseCache.cs`) is the same idea: an `IDistributedCache` on disk that saves free-tier quota while learning.

## Prerequisites

```powershell
docker run -d --name maf-redis -p 6379:6379 redis:7-alpine          # demo 3
docker run -d --name qdrant -p 6333:6333 -p 6334:6334 qdrant/qdrant  # demo 5
ollama pull all-minilm:l6-v2                                         # demo 5
```

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 6 (Operational Layer)\09-Caching"
```

Read [Program.cs](./Program.cs) top to bottom.
