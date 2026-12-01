# PHASE 4 · 10 — Dynamic agent selection

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

## What this lesson teaches

- An application-owned agent catalog with stable IDs, capabilities and descriptions.
- Deterministic keyword routing and confidence-gated fallback.
- Optional LLM selection from an allow-list, followed by application-side ID validation before dispatch.
- Why tenant authorization must be enforced by the registry/resolver and never delegated to a prompt.
- Difference from lesson 03: this is runtime selection from a registry, not round-robin chat or model-directed handoff.

## Three levels

1. **Deterministic baseline:** keyword matching selects a registry entry; this makes the policy easy to inspect and test.
2. **LLM-powered routing:** with `--live`, the model returns a structured `RoutingDecision`; the application validates the proposed ID and confidence before dispatch.
3. **Production pattern:** keep authorization and allow-list enforcement in application code, then add telemetry, evaluation, rate limits, and a human/generalist fallback. The lesson demonstrates the core safety boundary, not a complete production router.

The default demo is offline. `--live` invokes the configured model for both routing and the selected specialist's response.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\10-DynamicAgentSelection"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\10-DynamicAgentSelection" -- --live
```

Read [Program.cs](./Program.cs) top to bottom; it contains the lesson and numbered demos.
