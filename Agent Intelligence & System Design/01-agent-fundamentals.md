# 1. Agent fundamentals and architectures

## Idea

An agent is not simply a chat completion with a role prompt. It is a system that receives a goal, can choose among actions (often tools), observes their results, and continues until it reaches a stopping condition. A fixed sequence can still be useful, but it is a workflow rather than autonomous planning.

## Diagram

```text
request → model decision → action/tool → observation → model decision → final result
               ↑                                         │
               └─────────────────────────────────────────┘
```

## Where it appears

- [P1 · First Agent](../Phase%20-%201%20(Core%20Agents)/01-FirstAgent/README.md) introduces an agent run.
- [P4 · Workflow Basics](../Phase%20-%204%20(Workflows%20%26%20Multi-Agent)/01-WorkflowBasics/README.md) shows that deterministic graphs do not need an LLM.

## Failure scenario

Calling a fixed `A → B → C` pipeline “agentic” can hide the fact that the model never chooses an action. Conversely, giving a model tools without boundaries can let it take actions that are unnecessary or unsafe.

## Trade-offs

Use a workflow when steps and transitions are known and predictable. Use an agent when the next action depends on information discovered during execution. Many systems use a workflow to constrain an agent to a safe subtask.

## Experiment

Run P4·01 and draw its graph. Mark every place where application code decides the next step. Then compare with P1·04: identify which next action is selected by the model and which is enforced by the application.

## Interview questions

- **What makes a system agentic?** Explain goal-directed behavior, action selection, observations, and a stopping condition.
- **When would you use a workflow instead?** Give a predictable task where a fixed graph is easier to test and operate.
- **Does an agent framework make a model intelligent?** No; it supplies runtime abstractions, while model capability and system design determine behavior.
