# Agent Intelligence & System Design

This is a conceptual companion to the eight MAF implementation phases, not another framework phase. Read a topic, run its linked lesson, then explain the behavior and trade-offs without relying on the API names.

Each topic follows the same format: **idea, diagram, existing lesson, failure scenario, trade-offs, experiment, interview questions**. The experiments reuse existing projects; they are observational or small edits rather than another set of full-size projects.

## Topics

| # | Topic | Related MAF lessons |
|---|---|---|
| 1 | [Agent fundamentals and architectures](01-agent-fundamentals.md) | P1·01, P4·01 |
| 2 | [Reasoning and acting patterns](02-reasoning-and-acting.md) | P1·04, P4·02, P4·07 |
| 3 | [Goal decomposition and tool selection](03-planning-and-tool-selection.md) | P1·04, P1·05, P4·10 |
| 4 | [Memory, context, and knowledge](04-memory-context-and-knowledge.md) | P2·03, P2·04, P3 |
| 5 | [Autonomy, control, and human intervention](05-autonomy-and-control.md) | P2·05, P2·06, P4·05 |
| 6 | [Behavioral failures and diagnosis](06-failures-and-diagnosis.md) | P4·07, P6·01, P6·02, P6·07 |
| 7 | [Single-agent vs multi-agent design](07-single-vs-multi-agent.md) | P4·02–04, P4·10 |
| 8 | [Coordination, evaluation, and system design](08-coordination-evaluation-and-design.md) | P6·03, P6·04, P6·11, P8·03 |

## How to study

1. Read the concept and sketch the diagram from memory.
2. Run the linked lesson in its default deterministic mode first.
3. Use its opt-in live mode where available to observe model variability. Keep the prompt, inputs, and tools fixed when comparing runs.
4. Complete the experiment and record what changed, what failed, and what you would measure in production.
5. Answer the interview questions with a concrete example and a trade-off—not just a definition.

## Important distinction

An agent framework provides execution, tool, session, and workflow abstractions; it does not guarantee useful reasoning. Deterministic examples teach control flow and testable policy. LLM-driven examples teach variable model behavior. Production patterns combine model proposals with application-owned authorization, validation, budgets, observability, and evaluation.

The linked MAF lessons implement the mechanisms. This track explains the design decisions and failure modes behind them.
