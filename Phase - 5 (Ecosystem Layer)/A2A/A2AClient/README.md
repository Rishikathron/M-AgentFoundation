# PHASE 5 · A2A client

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../../README.md) and [API cheat sheet](../../../CHEATSHEET.md).

## What this lesson teaches

- Discover a remote agent through its well-known Agent Card and inspect its capabilities.
- Wrap the remote endpoint as a MAF `AIAgent` and keep multi-turn context in an `AgentSession`.
- Use a remote agent as a local agent's `AIFunction` tool.
- Use the raw A2A client SDK to demonstrate protocol-level interoperability with agents built in other frameworks/languages.

The discovery-only run makes no model request. `--verify` sends both a MAF and a raw SDK request to a server started with `--offline`; `--live` runs model-backed sessions, streaming and tool composition.

**Package status:** this lesson uses `Microsoft.Agents.AI.A2A` `1.28.0-preview.261106.1`. It is a preview integration package, not a stable MAF API; pin it and revalidate on upgrades.

## Run

Terminal 1:

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 5 (Ecosystem Layer)\A2A\A2AServer" -- --offline
```

Terminal 2:

```powershell
dotnet run --project "Phase - 5 (Ecosystem Layer)\A2A\A2AClient"
dotnet run --project "Phase - 5 (Ecosystem Layer)\A2A\A2AClient" -- --verify
```

To run the model-backed demonstrations, start the server without `--offline`, then run the client with `--live`. Those calls use the model configured in `MafStarterChat` and consume its quota.
