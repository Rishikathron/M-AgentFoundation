# 5. Autonomy, control, and human intervention

## Idea

Autonomy is a policy choice: which actions can run automatically, which require confirmation, and which are never allowed. Approval should be based on impact and reversibility—not on how confident the model sounds.

## Diagram

```text
model proposes action
        ↓
validate identity + permission + policy
        ├─ low risk → execute
        ├─ review required → human approves/edits/rejects → execute or stop
        └─ forbidden → reject and audit
```

## Where it appears

- [P2 · Human in the Loop](../Phase%20-%202%20(Engineering%20Layer)/05-HumanInTheLoop/README.md)
- [P2 · Security and Tenant Isolation](../Phase%20-%202%20(Engineering%20Layer)/06-SecurityAndTenantIsolation/README.md)
- [P4 · Workflow Checkpoints and HITL](../Phase%20-%204%20(Workflows%20%26%20Multi-Agent)/05-WorkflowCheckpointHITL/README.md)

## Failure scenario

An agent interprets “refund this” as permission to issue a refund, even though the user lacks authorization or the transaction is irreversible. A confirmation prompt alone is not security if the server does not re-check who approved it and what they approved.

## Trade-offs

More approvals reduce risk but add latency and operational work. Reserve automatic execution for low-impact, reversible actions; require clear, auditable approval for consequential side effects. Keep authorization checks in trusted application code.

## Experiment

Run the HITL lesson and classify each tool as read-only, reversible write, or irreversible/high impact. For each, specify who may approve, what exact arguments are shown, when approval expires, and what audit event should be recorded.

## Interview questions

- **When should an agent ask a human?** Discuss action impact, uncertainty, reversibility, and policy thresholds.
- **Is human approval a substitute for authorization?** No; validate the authenticated approver and their permission server-side.
- **How do you make approval auditable?** Bind it to the action and arguments, record the actor/time/decision, and prevent replay or stale approval.
