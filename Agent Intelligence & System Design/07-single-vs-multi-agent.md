# 7. Single-agent vs multi-agent design

## Idea

Use multiple agents when distinct roles, permissions, context boundaries, or parallel work create measurable value. Do not split a task just because it can be split: each agent adds coordination, latency, cost, and another failure mode.

## Diagram

```text
single agent:   request → one agent + tools → result

multi-agent:    request → coordinator → specialist(s) → aggregator → result
                                      ↘ parallel work ↗
```

## Where it appears

- [P4 · Sequential and Concurrent](../Phase%20-%204%20(Workflows%20%26%20Multi-Agent)/02-SequentialConcurrent/README.md)
- [P4 · Handoff and Group Chat](../Phase%20-%204%20(Workflows%20%26%20Multi-Agent)/03-HandoffAndGroupChat/README.md)
- [P4 · Agent as Tool](../Phase%20-%204%20(Workflows%20%26%20Multi-Agent)/04-AgentAsTool/README.md)
- [P4 · Dynamic Agent Selection](../Phase%20-%204%20(Workflows%20%26%20Multi-Agent)/10-DynamicAgentSelection/README.md)

## Failure scenario

Two agents produce conflicting answers and a coordinator forwards both without resolving the disagreement. Or agents repeat the same work, increasing cost while making the answer less consistent.

## Trade-offs

Parallel specialists can improve coverage and reduce wall-clock latency, but consume more tokens and need aggregation. A single agent is simpler and easier to trace. Start with one agent and add another only when an evaluation or system constraint justifies it.

## Experiment

Run the P4·02 concurrent fan-out and P4·03 group-chat lessons. Compare total calls, latency, overlapping work, and how the final answer is chosen. Then write one deterministic aggregation rule for conflicting findings and note what information it discards.

## Interview questions

- **When would you choose multiple agents?** Cite independent subtasks, specialization, isolation, or parallel latency—and a metric proving the benefit.
- **How should conflicting outputs be resolved?** Define a trusted aggregator, evidence requirements, abstention/escalation, and auditability.
- **What is the cost of multi-agent design?** Include model calls, coordination, latency, state, and compounded error probability.
