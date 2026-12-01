# 3. Goal decomposition and tool selection

## Idea

Planning turns a broad goal into manageable subgoals. Tool selection maps the current subgoal to a capability. The model may propose a plan or tool, but the application must own the available tool set, argument validation, authorization, and side-effect policy.

## Diagram

```text
goal → subgoals → choose capability → validate arguments/permission → execute → observe
                                           application-owned checks
```

## Where it appears

- [P1 · Function Tools](../Phase%20-%201%20(Core%20Agents)/04-FunctionTools/README.md) shows tool definitions and invocation.
- [P1 · Structured Output](../Phase%20-%201%20(Core%20Agents)/05-StructuredOutput/README.md) shows typed model output.
- [P4 · Dynamic Agent Selection](../Phase%20-%204%20(Workflows%20%26%20Multi-Agent)/10-DynamicAgentSelection/README.md) combines an LLM proposal with an allow-listed registry.

## Failure scenario

Two tools have vague, overlapping descriptions, so the model selects the wrong one. Or the model proposes a valid tool with an invalid argument. A syntactically valid tool call is not proof that the action is appropriate or authorized.

## Trade-offs

More tools can increase capability but make selection harder and expose more attack surface. Prefer narrow, well-named tools with precise descriptions and minimal permissions. For high-impact actions, separate proposal from approval and execution.

## Experiment

In P1·04, create two tools with deliberately overlapping descriptions. Ask the same question several times in `--live` mode and record tool choice, arguments, and whether the result solves the user’s goal. Then make the descriptions mutually exclusive and compare. Never connect this experiment to real side effects.

## Interview questions

- **How would you make tool selection more reliable?** Discuss clear schemas, smaller tool sets, examples, validation, and evaluation.
- **Can a model’s confidence authorize an action?** No; use application-side identity, permission checks, and policy.
- **How would you decompose an ambiguous task?** Clarify missing requirements, identify dependencies, choose bounded steps, and define completion criteria.
