# PHASE 4 · 09 — Declarative workflows

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

## What this lesson teaches

- Build a MAF `Workflow` from Foundry/Copilot Studio object-model YAML using `DeclarativeWorkflowBuilder`.
- Power Fx expressions, `SetVariable`, `ConditionGroup`, `Foreach`, `GotoAction`, and action events.
- Implement `ResponseAgentProvider` to adapt YAML `InvokeAzureAgent` steps to local MAF `AIAgent` instances. The included provider keeps conversations/sessions in memory; no Azure account is needed.
- The YAML business-process demo is offline. The agent-backed support-triage YAML is opt-in because it calls the configured model.

`Workflows/order-processing.yaml` demonstrates deterministic approval routing, a loop over fulfillment steps and a bounded retry. `Workflows/support-triage.yaml` demonstrates local agent invocation and structured response routing.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\09-DeclarativeWorkflows"
dotnet run --project "Phase - 4 (Workflows & Multi-Agent)\09-DeclarativeWorkflows" -- --live
```

Read [Program.cs](./Program.cs) and the YAML files in [Workflows](./Workflows).
