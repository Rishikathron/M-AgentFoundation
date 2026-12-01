# PHASE 5 · A2A server

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../../README.md) and [API cheat sheet](../../../CHEATSHEET.md).

## What this lesson teaches

- Publish a hosted MAF agent over A2A JSON-RPC and HTTP+JSON.
- Create an Agent Card describing skills, supported bindings and streaming capability.
- Keep A2A agent-to-agent communication distinct from MCP agent-to-tool communication.
- Test transport offline with a deterministic chat client, then switch to the shared starter model.

This is a loopback-only learning server with no authentication. Do not expose it to a network without authentication, authorization, tenant isolation, and TLS. A2A `contextId`/`taskId` are conversation identifiers, not credentials.

**Package status:** this lesson uses `Microsoft.Agents.AI.A2A` and `Microsoft.Agents.AI.Hosting.A2A.AspNetCore` `1.28.0-preview.261106.1`. These are preview integration packages; pin versions and revalidate when upgrading.

## Run

Start the deterministic server for protocol verification:

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 5 (Ecosystem Layer)\A2A\A2AServer" -- --offline
```

In another terminal, run the [A2A client](../A2AClient) with `--verify`. Agent-card URL: `http://127.0.0.1:5210/.well-known/agent-card.json`.

For model-backed responses, omit `--offline`; the server then reads model configuration from `MafStarterChat`.
