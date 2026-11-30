// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 4 · 07 — WORKFLOW LOOPS (cycles, exit conditions, reflection)          ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    Process Framework cycles: stepB.OnEvent("Retry").SendEventTo(stepA).       ║
// ║    AgentGroupChat with a TerminationStrategy + MaximumIterations.             ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    A loop is simply an edge that points BACK: AddEdge(a, b).AddEdge(b, a).    ║
// ║    Every trip around the loop is a new super-step. The loop ends when:        ║
// ║    • an executor stops sending messages (natural exit), or                    ║
// ║    • an executor calls context.RequestHaltAsync() (hard stop / guard).        ║
// ║    Loop counters live in WORKFLOW STATE (context.ReadOrInitStateAsync), not   ║
// ║    in fields → they are per run and are saved in checkpoints.                 ║
// ║                                                                              ║
// ║  PRODUCTION RULE: every loop needs a MAX-ITERATION GUARD. An LLM critic can   ║
// ║  disagree forever — and every round costs tokens.                             ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. Guess ↔ judge loop (binary search) with a guard + halt     (offline)    ║
// ║    2. Reflection loop: writer ↔ critic (code checks + LLM verdict), ≤ 3 rounds║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

Ui.Title("Phase 4 · 07 — Workflow loops");

await Ui.RunDemosAsync(
    ("Demo 1: Guess ↔ judge loop with a guard (offline)", GuessingLoopAsync),
    (args.Contains("--live", StringComparer.OrdinalIgnoreCase)
        ? ("Demo 2: Reflection loop (writer ↔ critic)", ReflectionLoopAsync)
        : ("Demo 2: Reflection loop (opt-in with --live)", LiveDemoSkippedAsync)));

async Task GuessingLoopAsync()
{
    foreach ((int secret, int maxAttempts) in new[] { (42, 10), (99, 3) })
    {
        var guesser = new GuesserExecutor();
        var judge = new JudgeExecutor(secret, maxAttempts);

        Workflow workflow = new WorkflowBuilder(guesser)
            .AddEdge(guesser, judge)
            .AddEdge(judge, guesser)          // ← the back-edge that makes the loop
            .WithOutputFrom(judge)
            .Build();

        Ui.Info($"Secret = {secret}, guard = {maxAttempts} attempts");
        await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, new Feedback(Hint.Start, 0));
        await foreach (WorkflowEvent evt in run.WatchStreamAsync())
        {
            switch (evt)
            {
                case GuessEvent g: Ui.Info($"   {g.Data}"); break;
                case WorkflowOutputEvent o: Ui.Agent("result", o.As<string>()!); break;
                case ExecutorFailedEvent f: throw f.Data ?? new InvalidOperationException($"{f.ExecutorId} failed");
            }
        }

        if (secret == 42)
        {
            Ui.Info("Mermaid — note the arrow going back from Judge to Guesser:");
            Console.WriteLine(WorkflowVisualizer.ToMermaidString(workflow));
        }
    }
}

async Task ReflectionLoopAsync()
{
    IChatClient chatClient = AIClients.CreateChatClient();
    AIAgent writer = chatClient.AsAIAgent(name: "Writer",
        instructions: "You write ONE marketing tagline. Output only the tagline, no quotes. If you get feedback, apply it.");
    AIAgent critic = chatClient.AsAIAgent(name: "Critic",
        instructions: "You review a tagline. Approve it only if it is catchy, clear and mentions the product. Otherwise give one concrete fix.");

    var writerExec = new WriterExecutor(writer);
    var criticExec = new CriticExecutor(critic, mustMention: "Green Bean", maxWords: 10, maxRounds: 3);

    Workflow workflow = new WorkflowBuilder(writerExec)
        .AddEdge(writerExec, criticExec)
        .AddEdge(criticExec, writerExec)      // feedback goes back to the writer
        .WithOutputFrom(criticExec)
        .Build();

    var brief = new Revision("Tagline for 'Green Bean', an eco-friendly coffee shop.", Feedback: null, Round: 1);
    Ui.User(brief.Brief);

    await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, brief);
    await foreach (WorkflowEvent evt in run.WatchStreamAsync())
    {
        switch (evt)
        {
            case RoundEvent r: Ui.Info($"   {r.Data}"); break;
            case WorkflowOutputEvent o: Ui.Agent("final", o.As<string>()!); break;
            case ExecutorFailedEvent f: throw f.Data ?? new InvalidOperationException($"{f.ExecutorId} failed");
            case WorkflowErrorEvent e: throw e.Exception ?? new InvalidOperationException("workflow failed");
        }
    }
}

Task LiveDemoSkippedAsync()
{
    Ui.Warn("Skipped to keep the default run offline. Use --live to call the configured model.");
    return Task.CompletedTask;
}

// ── Messages / events ─────────────────────────────────────────────────────────────────
public enum Hint { Start, TooLow, TooHigh }
public sealed record Feedback(Hint Hint, int LastGuess);
public sealed record SearchRange(int Low, int High);

public sealed record Revision(string Brief, string? Feedback, int Round);
public sealed record Draft(string Brief, string Text, int Round);

[Description("The critic's verdict on a tagline.")]
public sealed record Verdict(bool Approved, [property: Description("One concrete improvement, empty if approved")] string Feedback);

internal sealed class GuessEvent(string text) : WorkflowEvent(text);
internal sealed class RoundEvent(string text) : WorkflowEvent(text);

// ── Demo 1 executors ──────────────────────────────────────────────────────────────────
internal sealed class GuesserExecutor() : Executor<Feedback, int>("Guesser")
{
    public override async ValueTask<int> HandleAsync(Feedback message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        // Loop state lives in the workflow (per run, checkpointable) — not in a field.
        SearchRange range = await context.ReadOrInitStateAsync("range", () => new SearchRange(1, 100), cancellationToken: cancellationToken);
        range = message.Hint switch
        {
            Hint.TooLow => range with { Low = message.LastGuess + 1 },
            Hint.TooHigh => range with { High = message.LastGuess - 1 },
            _ => range,
        };
        await context.QueueStateUpdateAsync("range", range, cancellationToken: cancellationToken);

        int guess = (range.Low + range.High) / 2;
        await context.AddEventAsync(new GuessEvent($"guess {guess} (range {range.Low}..{range.High})"), cancellationToken);
        return guess;
    }
}

[SendsMessage(typeof(Feedback))]      // declares the message it sends back around the loop
[YieldsOutput(typeof(string))]
internal sealed class JudgeExecutor(int secret, int maxAttempts) : Executor<int>("Judge")
{
    public override async ValueTask HandleAsync(int guess, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        int attempts = await context.ReadOrInitStateAsync("attempts", () => 0, cancellationToken: cancellationToken) + 1;
        await context.QueueStateUpdateAsync("attempts", attempts, cancellationToken: cancellationToken);

        if (guess == secret)
        {
            // Natural exit: we simply do NOT send a message → nothing left to run → workflow ends.
            await context.YieldOutputAsync($"found {secret} in {attempts} attempts", cancellationToken);
            return;
        }

        if (attempts >= maxAttempts)
        {
            // Guard: stop the whole workflow, even if other executors still had work queued.
            await context.YieldOutputAsync($"gave up after {attempts} attempts (guard hit)", cancellationToken);
            await context.RequestHaltAsync();
            return;
        }

        await context.SendMessageAsync(new Feedback(guess < secret ? Hint.TooLow : Hint.TooHigh, guess), cancellationToken: cancellationToken);
    }
}

// ── Demo 2 executors ──────────────────────────────────────────────────────────────────
internal sealed class WriterExecutor(AIAgent writer) : Executor<Revision, Draft>("Writer")
{
    public override async ValueTask<Draft> HandleAsync(Revision message, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        string prompt = message.Feedback is null
            ? message.Brief
            : $"{message.Brief}\nPrevious attempt was rejected. Feedback: {message.Feedback}";
        AgentResponse response = await writer.RunAsync(prompt, cancellationToken: cancellationToken);
        string text = response.Text.Trim().Trim('"');
        await context.AddEventAsync(new RoundEvent($"round {message.Round} ✍ {text}"), cancellationToken);
        return new Draft(message.Brief, text, message.Round);
    }
}

[SendsMessage(typeof(Revision))]
[YieldsOutput(typeof(string))]
internal sealed class CriticExecutor(AIAgent critic, string mustMention, int maxWords, int maxRounds) : Executor<Draft>("Critic")
{
    public override async ValueTask HandleAsync(Draft draft, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        // 1) Cheap deterministic checks FIRST — no tokens spent on obviously bad drafts.
        string? feedback = null;
        int words = draft.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        if (!draft.Text.Contains(mustMention, StringComparison.OrdinalIgnoreCase)) feedback = $"Mention the product name '{mustMention}'.";
        else if (words > maxWords) feedback = $"Too long ({words} words). Use at most {maxWords} words.";

        // 2) Only then ask the LLM judge for the subjective quality call.
        if (feedback is null)
        {
            AgentResponse<Verdict> verdict = await critic.RunAsync<Verdict>(draft.Text, cancellationToken: cancellationToken);
            if (!verdict.Result.Approved) feedback = verdict.Result.Feedback;
        }

        if (feedback is null)
        {
            await context.AddEventAsync(new RoundEvent($"round {draft.Round} ✅ approved"), cancellationToken);
            await context.YieldOutputAsync(draft.Text, cancellationToken);
            return;
        }

        await context.AddEventAsync(new RoundEvent($"round {draft.Round} ✖ {feedback}"), cancellationToken);
        if (draft.Round >= maxRounds)
        {
            await context.YieldOutputAsync($"{draft.Text}   (best effort — stopped after {maxRounds} rounds)", cancellationToken);
            return;
        }

        await context.SendMessageAsync(new Revision(draft.Brief, feedback, draft.Round + 1), cancellationToken: cancellationToken);
    }
}
