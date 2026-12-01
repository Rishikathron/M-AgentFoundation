# 2. Reasoning and acting patterns

## Idea

**ReAct-style execution** alternates between model decisions and tool observations. **Plan-and-execute** first creates a plan, then runs steps, possibly revising it. **Reflection** asks a model to critique an output and revise it. These are patterns, not guarantees of correct internal reasoning; evaluate the visible actions and results.

## Diagram

```text
ReAct-style:       decide → act → observe → decide → act → answer
Plan-and-execute:  plan → execute step(s) → check result → revise/finish
Reflection:        draft → critique → revise → bounded finish
```

## Where it appears

- [P1 · Function Tools](../Phase%20-%201%20(Core%20Agents)/04-FunctionTools/README.md) demonstrates model tool calls.
- [P4 · Sequential/Concurrent](../Phase%20-%204%20(Workflows%20%26%20Multi-Agent)/02-SequentialConcurrent/README.md) demonstrates a fixed workflow sequence; it is not an LLM-generated plan.
- [P4 · Workflow Loops](../Phase%20-%204%20(Workflows%20%26%20Multi-Agent)/07-WorkflowLoops/README.md) has both a deterministic loop and an opt-in LLM writer/critic loop.

## Failure scenario

A reflection loop can repeat low-value revisions, and a plan can become stale when an early step returns unexpected data. ReAct-style tool use can also make many unnecessary calls if the model lacks a clear stopping rule.

## Trade-offs

ReAct-style interaction adapts well to discoveries but may have variable latency and tool-call count. Plan-and-execute is easier to inspect and constrain, but can over-plan or need replanning. Reflection may improve quality but adds model calls and does not guarantee correctness.

## Experiment

Use the same support task in P1·04 and P4·02: first let the agent choose tools as results arrive; then follow the explicit workflow order as a plan-and-execute-like baseline. Compare action count, unnecessary steps, answer quality, and what happens when one step fails. This is an observational comparison, not a dedicated canonical ReAct-vs-Plan-and-Execute implementation, and not proof that the model exposes its private reasoning.

## Interview questions

- **How do ReAct and plan-and-execute differ?** Contrast incremental action selection with explicit upfront planning and discuss replanning.
- **When is reflection worth its cost?** Use it when output quality matters and a bounded critique can detect concrete issues.
- **How do you prevent an agent from looping?** Mention step/call limits, deadlines, cancellation, and task-level success checks.
