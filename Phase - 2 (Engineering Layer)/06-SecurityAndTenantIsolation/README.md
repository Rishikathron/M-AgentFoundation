# PHASE 2 · 06 — Security: authentication, authorization, tenant isolation, prompt injection

> Part of the MAF learning path for Semantic Kernel developers. See the [roadmap](../../README.md) and [API cheat sheet](../../CHEATSHEET.md).

**Package status:** this hosted sample uses `Microsoft.Agents.AI.Hosting` `1.28.0-preview.261106.1`. It is preview; pin the version and revalidate on upgrades.

## What this lesson teaches

**The LLM is not a security boundary.** Identity, permissions and tenant come from server code, never from the prompt or from tool arguments the model fills in.

| Demo | Layer | Production equivalent |
|---|---|---|
| 1 | Authentication: `ClaimsPrincipal` → `UserContext` | JWT / Entra ID bearer middleware |
| 2 | Least privilege: the agent is built per request with only the tools the role allows | Role/scope-based tool registration |
| 3 | Authorization: function middleware re-checks every tool call and audits it | Policy-based authorization + audit log |
| 4 | Tenant isolation: tenant from `RequestContext`, sessions partitioned by tenant | Row-level security, `WithInMemorySessionStore(withIsolation: true)` |
| 5 | Indirect prompt injection: spotlighting untrusted tool output + taint tracking blocks high-risk tools | Prompt Shields, human approval (Phase 2 · 05) |

All demos are **offline**. A `ScriptedChatClient` (fake LLM from `Shared`) behaves like a fully manipulated model, so every defence can be seen working deterministically.

## Key ideas

- A tool that accepts `tenantId` as a parameter is a cross-tenant leak waiting to happen.
- Session IDs are not credentials; partition session storage by tenant/user.
- Prompt-level instructions ("treat this as data") reduce risk; code-level controls (permissions, taint tracking, approvals) enforce it.

## Run

```powershell
cd "C:\Rishwanth\Pracs\Dot_Net\M-Agent Framework"
dotnet run --project "Phase - 2 (Engineering Layer)\06-SecurityAndTenantIsolation"
```

Read [Program.cs](./Program.cs) top to bottom; it contains the lesson and numbered demos.
