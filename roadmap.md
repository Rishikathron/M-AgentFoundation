# Microsoft Agent Framework (MAF) -- Master Learning Roadmap

> **Goal:** Progress from .NET AI fundamentals to designing,
> implementing, evaluating, and operating production-grade agentic
> applications with Microsoft Agent Framework.
>
> **Environment:** .NET 10 · Visual Studio 2026 · OpenRouter · Ollama ·
> Qdrant · Docker

------------------------------------------------------------------------

## 1. Learning strategy

This roadmap combines three tracks:

1.  **Conceptual learning** -- understand why agentic systems work the
    way they do.
2.  **MAF implementation** -- study how Microsoft Agent Framework and
    related abstractions implement those concepts.
3.  **Practical engineering** -- experiment, build independently, test,
    evaluate, and defend design decisions.

Do not treat repository phase completion as mastery. A lesson is
complete only when you can explain the concept, trace the
implementation, experiment with it, and reproduce the essential
behaviour independently.

### Technology and abstraction boundaries

Throughout the roadmap, distinguish:

-   **Microsoft Agent Framework (MAF):** agent and workflow capabilities
    provided by the framework.
-   **Microsoft.Extensions.AI:** model-facing abstractions and
    chat-client middleware where applicable.
-   **Application code:** business logic, orchestration decisions,
    validation, persistence, and domain rules that you implement.
-   **External infrastructure:** OpenRouter, Ollama, Qdrant, Docker, and
    other services.

------------------------------------------------------------------------

## 2. Priority 1 -- Agent Fundamentals and Core MAF

**Objective:** Understand how an agent works and build a maintainable
single-agent application.

### Learning sequence

    Order Lesson                                 Source
  ------- -------------------------------------- ------------
        1 First Agent                            P1·01
        2 Agent Fundamentals and Architectures   Concept 01
        3 Agent Sessions                         P1·02
        4 Streaming                              P1·03
        5 Function Tools                         P1·04
        6 Structured Output                      P1·05
        7 Workflow Basics                        P4·01
        8 Middleware                             P2·01
        9 Testing with Mock LLMs                 P6·06

### Key concepts

-   Agent vs chatbot vs ordinary LLM API call.
-   Agent execution lifecycle.
-   Model interaction and tool invocation.
-   Sessions and conversation state.
-   Streaming.
-   Structured responses.
-   MAF vs Microsoft.Extensions.AI vs application logic.
-   Basic middleware and test seams.

### Project 1 -- Personal AI Assistant

Build independently using .NET 10 and MAF.

**Required features**

-   Single agent.
-   Conversation sessions.
-   Streaming responses.
-   Function tools.
-   Structured output.
-   Configurable real and fake model clients.
-   Basic middleware.
-   Unit tests.

**Completion criteria**

You can create an agent from a blank project, explain its execution
lifecycle, identify framework and application responsibilities, and test
the application without depending on a live model for every test.

------------------------------------------------------------------------

## 3. Priority 2 -- Reasoning, Acting and Reflection

**Objective:** Understand how an agent reasons about a task, selects
actions, observes results, and evaluates its output.

### Learning sequence

    Order Lesson                                Source
  ------- ------------------------------------- ------------
        1 Reasoning and Acting                  Concept 02
        2 ReAct-style execution                 Conceptual
        3 Plan-and-Execute                      Conceptual
        4 Reflection and Self-Critique          Conceptual
        5 Workflow Basics -- revisit            P4·01
        6 Sequential and Concurrent Workflows   P4·02
        7 Conditional Routing                   P4·06
        8 Workflow Loops                        P4·07
        9 Observability                         P6·01
       10 Reliability                           P6·07

### Important distinction: workflows vs planning

A fixed sequential workflow is not automatically Plan-and-Execute.

A genuine Plan-and-Execute implementation should demonstrate:

1.  An LLM generates a plan.
2.  The application validates the plan.
3.  Steps are executed.
4.  Results are evaluated.
5.  The plan is revised when necessary.
6.  Execution terminates when the goal is achieved or a defined limit is
    reached.

### Project 2 -- Intelligent Research Assistant

Extend Project 1.

**Required features**

-   ReAct-style execution.
-   Explicit planning and execution.
-   Writer and critic agents or components.
-   Reflection and revision.
-   Conditional routing.
-   Bounded loops.
-   Failure handling.
-   Execution traces.

### Evaluation experiment

Use 10 fixed research tasks to compare ReAct and Plan-and-Execute.
Measure:

-   Task success rate.
-   Number of tool calls.
-   Execution latency.
-   Token usage and cost.
-   Output quality.

Treat model-based scoring as one signal, not ground truth. Keep the task
set and evaluation criteria consistent across runs.

**Completion criteria**

You can explain why an agent selected an action, how it handles failure,
when reflection improves output, and what the measured trade-offs are
between approaches.

------------------------------------------------------------------------

## 4. Priority 3 -- Goal Decomposition and Tool Selection

**Objective:** Build systems that handle complex goals by decomposing
work and selecting appropriate tools or specialist agents.

### Learning sequence

    Order Lesson                            Source
  ------- --------------------------------- ------------
        1 Planning and Tool Selection       Concept 03
        2 Goal Decomposition                Conceptual
        3 Structured Plans and Validation   Conceptual
        4 Structured Output -- revisit      P1·05
        5 Agent as Tool                     P4·04
        6 Dynamic Agent Selection           P4·10
        7 Shared State                      P4·08
        8 Human in the Loop                 P2·05
        9 Security and Tenant Isolation     P2·06
       10 Workflow Checkpoints and HITL     P4·05

### Key concepts

-   Goal decomposition.
-   Task dependencies.
-   Structured plans and schema validation.
-   Tool and specialist selection.
-   Tool argument validation.
-   Shared execution state.
-   Replanning after failure.
-   Human approval and resumability.
-   Permission boundaries and tenant isolation.

### Project 3 -- Intelligent Task Planner

Extend Project 2.

**Required features**

-   Break complex goals into subtasks.
-   Identify task dependencies.
-   Select tools and specialist agents.
-   Validate tool arguments.
-   Enforce permissions.
-   Track shared execution state.
-   Replan after failures.
-   Support human approval.
-   Pause and resume execution where appropriate.

**Completion criteria**

The application can accept a complex goal, produce a validated execution
strategy, delegate work, track progress, and recover from failures with
bounded and controlled execution.

------------------------------------------------------------------------

## 5. Priority 4 -- Memory, Context and Knowledge

**Objective:** Understand how agents maintain useful context and
retrieve external knowledge.

### Learning sequence

    Order Lesson                             Source
  ------- ---------------------------------- ------------
        1 Memory and Context Architectures   Concept 04
        2 Chat History                       P2·03
        3 Memory Context Providers           P2·04
        4 RAG and Vector Search              P3·01
        5 Agentic RAG                        P3·02

### Key concepts

-   Short-term vs long-term memory.
-   Conversation history vs durable memory.
-   Context-window management.
-   Embeddings and vector search.
-   Semantic retrieval.
-   Chunking and metadata.
-   Dense and sparse retrieval.
-   BM25, hybrid retrieval, and RRF.
-   Reranking and retrieval evaluation.
-   Agent-controlled retrieval and context injection.

### Project 4 -- Intelligent Knowledge Assistant

Bring forward the concepts and infrastructure explored in the Semantic
Kernel POC.

**Required features**

-   PDF ingestion.
-   Text and image extraction where supported by the chosen pipeline.
-   Chunking and metadata.
-   Ollama embedding experiments.
-   Qdrant vector storage.
-   Dense and sparse retrieval.
-   Hybrid search with RRF.
-   Retrieval evaluation.
-   Agent-controlled retrieval.
-   Grounded answers with source references.

**Completion criteria**

You can explain conventional RAG vs Agentic RAG, trace the retrieval
pipeline, evaluate retrieval quality, and build the application using
MAF with your existing .NET infrastructure.

------------------------------------------------------------------------

## 6. Priority 5 -- Autonomy, Control and Safety

**Objective:** Give agents useful capabilities without losing control
over their behaviour.

### Learning sequence

    Order Lesson                                     Source
  ------- ------------------------------------------ ------------
        1 Autonomy, Control and Safety               Concept 05
        2 Human in the Loop -- revisit               P2·05
        3 Security and Tenant Isolation -- revisit   P2·06
        4 Guardrails                                 P6·02
        5 Input and Output Validation                Conceptual
        6 Tool Permissions                           Conceptual
        7 Workflow Checkpoints -- revisit            P4·05

### Key concepts

-   Levels of agent autonomy.
-   Human approval.
-   Tool authorization.
-   Prompt injection and untrusted input.
-   Tenant isolation.
-   Guardrails and validation.
-   Execution boundaries.
-   Cancellation and termination.
-   Safe failure behaviour.

### Project 5 -- Controlled Autonomous Assistant

Build an assistant that can perform permitted actions independently but
requires human approval for sensitive operations.

**Completion criteria**

You can define what an agent may do autonomously, what requires
authorization, and how to prevent unsafe or unintended execution.

------------------------------------------------------------------------

## 7. Priority 6 -- Single-Agent vs Multi-Agent Architecture

**Objective:** Understand when multiple agents are justified and how
they collaborate.

### Learning sequence

    Order Lesson                                           Source
  ------- ------------------------------------------------ ------------
        1 Single vs Multi-Agent Architecture               Concept 07
        2 Sequential and Concurrent Workflows -- revisit   P4·02
        3 Handoff and Group Chat                           P4·03
        4 Agent as Tool -- revisit                         P4·04
        5 Dynamic Agent Selection -- revisit               P4·10

### Key concepts

-   Single-agent and multi-agent architectures.
-   Agent specialization.
-   Sequential collaboration.
-   Concurrent execution.
-   Handoff and group chat.
-   Delegation and agent communication.
-   Coordination overhead.
-   Choosing the simplest architecture that meets the requirements.

### Project 6 -- Multi-Agent Release Notes Assistant

Evolve the existing Semantic Kernel Release Notes Assistant, which
previously used a single-agent approach, into a MAF-based multi-agent
system.

**Potential specialist responsibilities**

-   Document Agent -- PDF extraction and document understanding.
-   Retrieval Agent -- Qdrant search.
-   Analysis Agent -- compare and interpret changes.
-   Response Agent -- produce grounded answers.
-   Coordinator -- route work and combine results.

**Experiments**

Compare:

1.  Single-agent orchestration.
2.  Sequential multi-agent orchestration.
3.  Concurrent multi-agent orchestration.
4.  Handoff-based collaboration.

**Completion criteria**

You can explain the trade-offs and defend why a particular architecture
is appropriate instead of adding agents without a clear need.

------------------------------------------------------------------------

## 8. Priority 7 -- Coordination, Evaluation and System Design

**Objective:** Coordinate complex agent systems and evaluate their
overall quality.

### Learning sequence

    Order Lesson                           Source
  ------- -------------------------------- ------------
        1 Coordination and System Design   Concept 08
        2 Shared State -- revisit          P4·08
        3 Checkpoints -- revisit           P4·05
        4 Evaluation and Quality           P6·03
        5 Agent Behaviour Evaluation       P6·04
        6 Evaluation Harness               P6·11
        7 Declarative Workflows            P4·09

### Key concepts

-   Agent coordination patterns.
-   Shared state management.
-   Workflow state transitions.
-   Deterministic vs dynamic orchestration.
-   Evaluation datasets and criteria.
-   Quality metrics.
-   Behaviour evaluation.
-   Regression testing.
-   Workflow debugging.

### Project 7 -- Agent Evaluation Framework

Create a reusable evaluation framework for the previous projects.

**Suggested measurements**

-   Task completion.
-   Tool-selection accuracy.
-   Retrieval quality.
-   Response grounding.
-   Hallucination indicators.
-   Execution time.
-   Token consumption and cost.
-   Reliability and failure rate.

**Completion criteria**

You can measure whether an agent system is improving using repeatable
tests and explicit criteria rather than relying only on a few successful
conversations.

------------------------------------------------------------------------

## 9. Priority 8 -- Behavioural Failures and Operations

**Objective:** Understand how agents fail in real environments and how
to operate them reliably.

### Learning sequence

    Order Lesson                            Source
  ------- --------------------------------- ------------
        1 Behavioural Failures              Concept 06
        2 Observability -- revisit          P6·01
        3 Guardrails -- revisit             P6·02
        4 DevUI and Debugging               P6·05
        5 Reliability -- revisit            P6·07
        6 Rate Limiting and Cost Tracking   P6·08
        7 Caching                           P6·09
        8 LLM Gateway                       P6·10
        9 Middleware -- revisit             P2·01

### Key concepts

-   Infinite loops and repeated tool calls.
-   Invalid or hallucinated tool arguments.
-   Non-terminating agents.
-   Retry strategies.
-   Timeouts and cancellation.
-   Rate limits and token budgets.
-   Caching and invalidation.
-   Provider failures.
-   Logging, tracing, and metrics.
-   Cost management.

### Existing caching experiment to revisit

Revisit the custom disk-backed `IDistributedCache` implementation
integrated through:

`chatClient.AsBuilder().UseDistributedCache(cache).Build()`

Investigate:

-   Cache keys.
-   Cache hits and misses.
-   Cache invalidation.
-   Response replay.
-   Behaviour with identical prompts.
-   Differences between cached and live model calls.
-   Application-level caching vs gateway-level caching.

### Project 8 -- Production-Ready Agent Runtime

Extend earlier projects with reliability, observability, operational
controls, caching, and cost management.

**Completion criteria**

You can diagnose agent failures, control execution, observe system
behaviour, and manage model consumption.

------------------------------------------------------------------------

## 10. Priority 9 -- Ecosystem, Hosting and Enterprise Architecture

**Objective:** Deploy, integrate, and operate agent systems beyond local
development.

### Learning sequence

    Order Lesson                  Source
  ------- ----------------------- --------
        1 Custom Extensibility    P2·07
        2 Multimodal Agents       P2·08
        3 A2A Protocol            P5
        4 MCP                     P5
        5 ASP.NET Core Hosting    P7·01
        6 Sessions and Scaling    P7·02
        7 Containerization        P7·03
        8 Foundry Hosted Agents   P7·04
        9 Crash Recovery          P8·01
       10 Durable Agents          P8·02
       11 Production Case Study   P8·03

### Key concepts

-   MCP vs function tools.
-   A2A communication.
-   External agent interoperability.
-   Multimodal processing.
-   Dependency injection and custom abstractions.
-   ASP.NET Core integration.
-   Session persistence.
-   Horizontal scaling.
-   Docker deployment.
-   Durable execution.
-   Crash recovery.
-   Enterprise architecture.

### Final Project -- Enterprise Multi-Agent Application

Combine the previous projects into a deployable application.

**Expected capabilities**

-   Multiple specialist agents.
-   Workflow orchestration.
-   RAG integration.
-   Shared state.
-   Human approval.
-   Observability.
-   Evaluation.
-   Caching.
-   Cost management.
-   ASP.NET Core hosting.
-   Docker deployment.
-   Recovery and persistence.

**Completion criteria**

You can design, implement, test, deploy, and explain an end-to-end
agentic application using .NET and MAF.

------------------------------------------------------------------------

## 11. Complete M-AgentFoundation repository mapping

This table maps the existing repository phases to the learning
priorities. Some lessons intentionally appear in multiple priorities
because they are revisited at greater depth.

  Repository phase           Lessons     Learning priorities
  -------------------------- ----------- ---------------------
  P1 -- Core                 P1·01--05   1, 3
  P2 -- Agent capabilities   P2·01--08   1, 3, 4, 5, 9
  P3 -- RAG                  P3·01--02   4
  P4 -- Workflows            P4·01--10   1, 2, 3, 6, 7
  P5 -- Interoperability     A2A, MCP    9
  P6 -- Engineering          P6·01--11   1, 2, 7, 8
  P7 -- Hosting              P7·01--04   9
  P8 -- Durability           P8·01--03   9

> Follow the actual lesson names and contents in the repository if they
> differ from these labels. The roadmap is a learning sequence, not a
> claim that every capability is implemented natively by MAF.

------------------------------------------------------------------------

## 12. Practical project progression

  ------------------------------------------------------------------------
                         Stage Project               Main outcome
  ---------------------------- --------------------- ---------------------
                             1 Personal AI Assistant Single-agent
                                                     fundamentals

                             2 Intelligent Research  Reasoning and
                               Assistant             reflection

                             3 Intelligent Task      Goal decomposition
                               Planner               and delegation

                             4 Intelligent Knowledge Memory and RAG
                               Assistant             

                             5 Controlled Autonomous Safety and
                               Assistant             permissions

                             6 Multi-Agent Release   Multi-agent
                               Notes Assistant       collaboration

                             7 Agent Evaluation      Repeatable evaluation
                               Framework             

                             8 Production-Ready      Reliability and
                               Agent Runtime         operations

                             9 Enterprise            End-to-end production
                               Multi-Agent           architecture
                               Application           
  ------------------------------------------------------------------------

Projects can reuse components from earlier stages. Avoid rebuilding
infrastructure unnecessarily; focus each project on the new learning
objectives.

------------------------------------------------------------------------

## 13. Standard lesson-completion cycle

Every lesson should follow this cycle:

1.  **Conceptual understanding** -- understand the problem, why the
    concept exists, and when it is useful.
2.  **MAF implementation analysis** -- inspect the actual repository
    code, APIs, interfaces, and execution flow.
3.  **Abstraction identification** -- distinguish MAF,
    Microsoft.Extensions.AI, application logic, and external
    infrastructure.
4.  **Experimentation** -- change configurations, test prompts, use fake
    and real model clients, and observe behaviour.
5.  **Independent implementation** -- build a smaller implementation
    without copying the original demo.
6.  **Testing and debugging** -- validate success cases, failure cases,
    edge cases, and execution traces.
7.  **Knowledge validation** -- explain the implementation, defend
    design decisions, and answer interview-style questions.

### Lesson completion checklist

A lesson is complete only when you can:

-   [ ] Explain the concept in your own words.
-   [ ] Explain why it is needed and when not to use it.
-   [ ] Identify the relevant MAF APIs and abstractions.
-   [ ] Trace the actual implementation.
-   [ ] Distinguish framework behaviour from application logic.
-   [ ] Run at least one meaningful experiment.
-   [ ] Implement the core idea independently.
-   [ ] Test at least one failure or edge case.
-   [ ] Explain the design trade-offs.

------------------------------------------------------------------------

## 14. Progress tracker

Use the checklists below to track lesson and project completion. Check a
milestone only after meeting its completion criteria.

### Priority 1 -- Agent Fundamentals

-   [ ] P1·01 -- First Agent
-   [ ] Concept 01 -- Agent Fundamentals
-   [ ] P1·02 -- Agent Sessions
-   [ ] P1·03 -- Streaming
-   [ ] P1·04 -- Function Tools
-   [ ] P1·05 -- Structured Output
-   [ ] P4·01 -- Workflow Basics
-   [ ] P2·01 -- Middleware
-   [ ] P6·06 -- Testing with Mock LLMs
-   [ ] Project 1 -- Personal AI Assistant

### Priority 2 -- Reasoning and Reflection

-   [ ] Concept 02 -- Reasoning and Acting
-   [ ] ReAct execution
-   [ ] Plan-and-Execute
-   [ ] Reflection and Self-Critique
-   [ ] P4·01 -- Workflow Basics (revisit)
-   [ ] P4·02 -- Sequential and Concurrent
-   [ ] P4·06 -- Conditional Routing
-   [ ] P4·07 -- Workflow Loops
-   [ ] P6·01 -- Observability
-   [ ] P6·07 -- Reliability
-   [ ] Project 2 -- Intelligent Research Assistant

### Priority 3 -- Planning and Tool Selection

-   [ ] Concept 03 -- Planning and Tool Selection
-   [ ] Goal Decomposition
-   [ ] Structured Plans and Validation
-   [ ] P1·05 -- Structured Output (revisit)
-   [ ] P4·04 -- Agent as Tool
-   [ ] P4·10 -- Dynamic Agent Selection
-   [ ] P4·08 -- Shared State
-   [ ] P2·05 -- Human in the Loop
-   [ ] P2·06 -- Security and Tenant Isolation
-   [ ] P4·05 -- Checkpoints and HITL
-   [ ] Project 3 -- Intelligent Task Planner

### Priority 4 -- Memory and Knowledge

-   [ ] Concept 04 -- Memory and Context
-   [ ] P2·03 -- Chat History
-   [ ] P2·04 -- Memory Context Providers
-   [ ] P3·01 -- RAG and Vector Search
-   [ ] P3·02 -- Agentic RAG
-   [ ] Project 4 -- Intelligent Knowledge Assistant

### Priority 5 -- Autonomy and Safety

-   [ ] Concept 05 -- Autonomy, Control and Safety
-   [ ] P2·05 -- Human in the Loop (revisit)
-   [ ] P2·06 -- Security (revisit)
-   [ ] P6·02 -- Guardrails
-   [ ] Input/Output Validation
-   [ ] Tool Permissions
-   [ ] P4·05 -- Checkpoints (revisit)
-   [ ] Project 5 -- Controlled Autonomous Assistant

### Priority 6 -- Multi-Agent Architecture

-   [ ] Concept 07 -- Single vs Multi-Agent Architecture
-   [ ] P4·02 -- Sequential and Concurrent (revisit)
-   [ ] P4·03 -- Handoff and Group Chat
-   [ ] P4·04 -- Agent as Tool (revisit)
-   [ ] P4·10 -- Dynamic Agent Selection (revisit)
-   [ ] Project 6 -- Multi-Agent Release Notes Assistant

### Priority 7 -- Coordination and Evaluation

-   [ ] Concept 08 -- Coordination and System Design
-   [ ] P4·08 -- Shared State (revisit)
-   [ ] P4·05 -- Checkpoints (revisit)
-   [ ] P6·03 -- Evaluation and Quality
-   [ ] P6·04 -- Agent Behaviour Evaluation
-   [ ] P6·11 -- Evaluation Harness
-   [ ] P4·09 -- Declarative Workflows
-   [ ] Project 7 -- Agent Evaluation Framework

### Priority 8 -- Operations and Reliability

-   [ ] Concept 06 -- Behavioural Failures
-   [ ] P6·01 -- Observability (revisit)
-   [ ] P6·02 -- Guardrails (revisit)
-   [ ] P6·05 -- DevUI and Debugging
-   [ ] P6·07 -- Reliability (revisit)
-   [ ] P6·08 -- Rate Limiting and Cost Tracking
-   [ ] P6·09 -- Caching
-   [ ] P6·10 -- LLM Gateway
-   [ ] P2·01 -- Middleware (revisit)
-   [ ] Project 8 -- Production-Ready Agent Runtime

### Priority 9 -- Enterprise and Ecosystem

-   [ ] P2·07 -- Custom Extensibility
-   [ ] P2·08 -- Multimodal Agents
-   [ ] P5 -- A2A
-   [ ] P5 -- MCP
-   [ ] P7·01 -- ASP.NET Core Hosting
-   [ ] P7·02 -- Sessions and Scaling
-   [ ] P7·03 -- Containerization
-   [ ] P7·04 -- Foundry Hosted Agents
-   [ ] P8·01 -- Crash Recovery
-   [ ] P8·02 -- Durable Agents
-   [ ] P8·03 -- Production Case Study
-   [ ] Final Project -- Enterprise Multi-Agent Application

------------------------------------------------------------------------

## 15. Working rules for this learning journey

1.  Follow the priority order. Do not jump to multi-agent implementation
    before understanding single-agent execution.
2.  Inspect the actual lesson code before making assumptions about
    framework behaviour.
3.  Verify API names, package versions, and capabilities against the
    repository and the installed MAF version. Framework APIs evolve.
4.  Do not assume a concept is MAF-native just because it appears in a
    MAF sample. Identify whether it is framework functionality, a
    Microsoft.Extensions.AI abstraction, application logic, or external
    infrastructure.
5.  Use fake model clients for deterministic unit tests and real model
    providers for integration experiments.
6.  Keep experiments reproducible. Record prompts, model configuration,
    settings, outputs, tool calls, latency, and cost where relevant.
7.  Build independently after studying a lesson. Copying a demo is not
    proof of mastery.
8.  Revisit earlier concepts when later projects introduce more
    demanding requirements.
9.  Prefer the simplest architecture that meets the requirements. More
    agents do not automatically mean a better system.
10. Mark a priority complete only after its project and mastery criteria
    are satisfied.

------------------------------------------------------------------------

## 16. Starting point

**Start with Priority 1, lesson P1·01 -- First Agent.**

Do not rush into Project 1 immediately. First understand the
foundations, inspect the actual lesson implementation, trace the agent
execution lifecycle, and experiment with the sample.

The objective is not merely to complete P1--P8. It is to become capable
of designing an agentic system from a blank .NET project, explaining
every important abstraction, testing its behaviour, and defending its
architecture.

**Mastery target:** Real engineering knowledge of Microsoft Agent
Framework and production-grade agentic application development in .NET.
