# PHASE 7 · 02 — Sessions and scaling out

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

**Package status:** `Microsoft.Agents.AI.Hosting` `1.28.0-preview.261106.1` is used for the hosting/session integration. It is preview; pin the version and revalidate on upgrades.

Production runs **several instances** of the agent service behind a load balancer. Any request can land on any instance, so conversations must live in a **shared session store**, not in process memory. This lesson starts real ASP.NET Core instances in one process, puts a round-robin load balancer in front of them, and uses Redis as the store.

## What this lesson teaches

| Demo | Concept |
|---|---|
| 1 | **The problem**: `InMemoryAgentSessionStore` + 2 instances → turn 2 returns 404 on the other instance |
| 2 | **The fix**: [RedisAgentSessionStore](./RedisAgentSessionStore.cs) shared by 3 instances; turns 1, 2 and 3 run on A, B and C |
| 3 | **Tenant partitions**: `AgentSessionStoreKey(...).WithPartition("tenant", …)`; another tenant can't load the conversation |
| 4 | **Lifetime**: sliding TTL (idle conversations expire by themselves) and `DELETE` ("right to be forgotten") |
| 5 | **Concurrency**: two simultaneous turns on two instances → *lost update*; fixed with a per-conversation Redis lock |
| 6 | **Resilience**: kill an instance mid-conversation; the others continue it |

## MAF APIs

| API | Role |
|---|---|
| `AgentSessionStore` | Abstract store: `GetSessionAsync` / `SaveSessionAsync` / `DeleteSessionAsync` (+ `GetOrCreateSessionAsync`) |
| `AgentSessionStoreKey(sessionId, partitions).WithPartition(name, value)` | Key = conversation id + partitions (tenant, user…) |
| `AIHostAgent(agent, store, identity)` | Wraps an agent with a store: `GetOrCreateSessionAsync(key)`, `SaveSessionAsync(key, session)` |
| `InMemoryAgentSessionStore` | Built-in, single instance only (dev/tests) |
| `builder.AddAIAgent(...).WithSessionStore(store)` / `.WithInMemorySessionStore(withIsolation: true)` | Hosting registration used by the OpenAI-compatible endpoints |
| `agent.SerializeSessionAsync` / `DeserializeSessionAsync` | What the Redis store uses internally: the session is plain JSON |

SK comparison: in Semantic Kernel you serialized `ChatHistory` to your own DB and reloaded it on each call. MAF standardises that contract as `AgentSessionStore`, so hosting components can use any store.

## Production notes

- **Stateless instances + external state** is what makes autoscaling, rolling deploys and crash recovery safe.
- Choose a store by need. Redis is fast and has TTLs, but persistence depends on its configuration. Cosmos DB, SQL or Table Storage give durability and queries. Some teams write sessions to Redis and archive them to a database.
- Partition by tenant (and user) taken from the **authenticated** identity, never from the request body.
- Concurrent turns are real (double clicks, retries, multiple tabs). Use a lock, optimistic concurrency (ETag/version), or a per-conversation queue.
- Long conversations grow the JSON. Combine this with history reduction ([Phase 2 · 03](../../Phase%20-%202%20(Engineering%20Layer)/03-ChatHistoryManagement/README.md)).

## Run

```powershell
docker start maf-redis    # or: docker run -d --name maf-redis -p 6379:6379 redis:7-alpine
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 7 (Hosting & Deployment)\02-SessionsAndScaling"            # fake model
dotnet run --project "Phase - 7 (Hosting & Deployment)\02-SessionsAndScaling" -- --live  # real model
```

Keys are written under `maf:p7-02:*` and deleted at the end of the run.

Read [RedisAgentSessionStore.cs](./RedisAgentSessionStore.cs) first, then [Program.cs](./Program.cs).
