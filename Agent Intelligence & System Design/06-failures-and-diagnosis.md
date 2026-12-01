# 6. Behavioral failures and diagnosis

## Idea

Agent failures can arise from the model, prompt, context, tools, orchestration, provider, or policy boundary. Diagnose the trace and the failed goal—not just the final text. Separate model variance from deterministic application bugs.

## Diagram

```text
goal → prompt/context → model decision → tool/policy → observation → next decision
   inspect inputs         inspect choice    inspect result     inspect stopping rule
```

## Where it appears

- [P4 · Workflow Loops](../Phase%20-%204%20(Workflows%20%26%20Multi-Agent)/07-WorkflowLoops/README.md)
- [P6 · Observability](../Phase%20-%206%20(Operational%20Layer)/01-Observability/README.md)
- [P6 · Guardrails](../Phase%20-%206%20(Operational%20Layer)/02-GuardRails/README.md)
- [P6 · Reliability](../Phase%20-%206%20(Operational%20Layer)/07-Reliability/README.md)

## Failure scenario

The agent repeatedly calls a search tool because the tool response is empty, while the actual root cause is a bad query schema. Adding retries may amplify cost without fixing the issue. Another common error is treating a plausible answer as successful completion when a required action never happened.

## Trade-offs

More retries and model fallbacks may improve availability but can hide defects, increase spend, or change behavior. Prefer bounded retries, explicit fallback semantics, traces with safe redaction, and a failure metric that reflects the user’s goal.

## Experiment

In P4·07, compare the successful and guard-hit runs. Identify the stopping condition and what the caller can distinguish. Then inspect P6·01’s trace and P6·07’s retry/fallback output; classify each failure as model, tool, policy, or infrastructure.

## Interview questions

- **How do you diagnose a wrong tool call?** Inspect input/context, available schemas, model choice, policy decision, and tool result.
- **When should you retry an LLM call?** Retry transient failures with bounded backoff; do not retry permanent validation or authorization errors.
- **How do you know the agent completed the task?** Define observable success criteria and verify the resulting state, not just the prose.
