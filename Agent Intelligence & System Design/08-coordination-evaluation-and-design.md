# 8. Coordination, evaluation, and system design

## Idea

Evaluation should measure task success and safety, not whether an answer merely sounds good. A production design connects requirements to measurable outcomes, then uses traces and representative evaluations to improve behavior. LLM-as-judge is one signal, not ground truth.

## Diagram

```text
requirements → dataset → agent runs → task/safety metrics → gates
                              │                           │
                              └──── traces + review ──────┘
```

## Where it appears

- [P6 · Evaluation Quality](../Phase%20-%206%20(Operational%20Layer)/03-Evaluation-Quality/README.md)
- [P6 · Evaluation Agent Behavior](../Phase%20-%206%20(Operational%20Layer)/04-Evaluation-AgentBehavior/README.md)
- [P6 · Evaluation Harness](../Phase%20-%206%20(Operational%20Layer)/11-EvaluationHarness/README.md)
- [P8 · Production Case Study](../Phase%20-%208%20(Advanced%20Enterprise)/03-ProductionCaseStudy/README.md)

## Failure scenario

A candidate prompt improves similarity to reference answers while skipping a required tool or leaking protected data. A single LLM judge score can also fluctuate or reward confident but unsupported output.

## Trade-offs

Deterministic checks are cheap and repeatable but only cover explicit rules. Human review is valuable but expensive. LLM judges scale to nuanced criteria but need calibration, sampling, and bias checks. Use multiple complementary measures and track regressions by case.

## Experiment

Run P6·11 offline and compare the simulated v1/v2 scorecard: note how F1 can improve while task correctness regresses. Then, if quota permits, run `--live --judge` and compare repeated runs. Record variance and which assertions should remain deterministic release gates.

## Interview questions

- **How would you evaluate an agent before release?** Describe a versioned dataset, task/safety metrics, regression gates, human review, and representative live runs.
- **Why not rely on an LLM judge?** It is itself a model with variance and bias; calibrate it against humans and pair it with deterministic checks.
- **How do you design an ambiguous, long-running agent system?** Clarify success criteria, use bounded steps and durable state, define approvals/failure paths, and observe cost and outcomes.
