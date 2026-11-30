using MafLearning.Shared;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Agents.AI.Workflows.Checkpointing;

// Messages that flow between executors are stored in checkpoints, so they must be JSON-serializable.
public sealed record Order(string Id, string Customer, decimal Amount, string Address);

/// <summary>
///   Validate ──▶ Reserve stock ──▶ Charge card ──▶ Ship        (one super-step each)
///
/// Every step that touches the outside world writes to a <see cref="Ledger"/> (think: payment
/// provider, warehouse API). Hooks let the demos inject failures before/after a side effect.
/// </summary>
public sealed class OrderPipeline(
    Ledger ledger,
    Action<string>? beforeEffect = null,
    Action<string>? afterEffect = null,
    bool idempotent = true)
{
    public static Order SampleOrder { get; } = new("1001", "Asha", 149.99m, "12 MG Road, Bengaluru");
    public static Order PoBoxOrder { get; } = new("2002", "Vikram", 89.50m, "PO Box 77, Chennai");

    private readonly Dictionary<string, int> _executions = [];

    public string ExecutionSummary() => string.Join(", ", _executions.Select(kv => $"{kv.Key}={kv.Value}"));

    // A fresh Workflow per run/resume, just like a restarted process would build it.
    public Workflow Build()
    {
        Func<Order, Order> validate = order => Step("Validate", order, () =>
        {
            if (order.Amount <= 0) throw new ArgumentException("Amount must be positive");
        });
        Func<Order, Order> reserve = order => Step("Reserve", order, () =>
            SideEffect($"{order.Id}:reserve", $"RESERVE 1 item for #{order.Id}"));
        Func<Order, Order> charge = order => Step("Charge", order, () =>
            SideEffect($"{order.Id}:charge", $"CHARGE {order.Amount:0.00} to {order.Customer}"));
        Func<Order, string> ship = order =>
        {
            Step("Ship", order, () => SideEffect($"{order.Id}:ship", $"SHIP #{order.Id} to {order.Address}"));
            return $"Order #{order.Id} for {order.Customer} shipped ✔";
        };

        ExecutorBinding v = validate.BindAsExecutor("Validate");
        ExecutorBinding r = reserve.BindAsExecutor("Reserve");
        ExecutorBinding c = charge.BindAsExecutor("Charge");
        ExecutorBinding s = ship.BindAsExecutor("Ship");

        return new WorkflowBuilder(v)
            .AddEdge(v, r)
            .AddEdge(r, c)
            .AddEdge(c, s)
            .WithOutputFrom(s)
            .Build();
    }

    private Order Step(string name, Order order, Action effect)
    {
        lock (_executions) _executions[name] = _executions.GetValueOrDefault(name) + 1;
        Ui.Info($"   ▶ {name}");
        beforeEffect?.Invoke(name);
        effect();
        afterEffect?.Invoke(name);
        return order;
    }

    private void SideEffect(string idempotencyKey, string entry)
    {
        if (!idempotent) { ledger.Record(entry); return; }
        if (!ledger.RecordOnce(idempotencyKey, entry))
            Ui.Info($"     ↺ '{idempotencyKey}' already done (idempotency key hit) — skipped");
    }
}

/// <summary>A tiny append-only file standing in for an external system (payments, warehouse).</summary>
public sealed class Ledger(string path)
{
    public IReadOnlyList<string> Entries =>
        File.Exists(path) ? [.. File.ReadAllLines(path).Select(l => l.Split('|')[^1])] : [];

    public void Record(string entry) => File.AppendAllLines(path, [entry]);

    /// <summary>Records the entry only if the key was never seen. Returns false on a duplicate.</summary>
    public bool RecordOnce(string key, string entry)
    {
        if (File.Exists(path) && File.ReadLines(path).Any(l => l.StartsWith(key + "|"))) return false;
        File.AppendAllLines(path, [$"{key}|{entry}"]);
        return true;
    }
}

/// <summary>Outcome of watching a run until it produces output or fails.</summary>
public sealed record RunResult(string? Output, Exception? Error)
{
    public bool Succeeded => Error is null && Output is not null;

    public override string ToString() =>
        Output ?? (Error is not null ? $"FAILED — {Error.GetType().Name}: {Error.Message}" : "stopped without output");

    public static async Task<RunResult> WatchAsync(StreamingRun run)
    {
        await foreach (WorkflowEvent evt in run.WatchStreamAsync())
        {
            switch (evt)
            {
                case WorkflowOutputEvent output:
                    return new RunResult(output.As<string>(), null);
                case ExecutorFailedEvent failed:
                    return new RunResult(null, failed.Data ?? new Exception($"{failed.ExecutorId} failed"));
                case WorkflowErrorEvent error:
                    return new RunResult(null, error.Data as Exception ?? new Exception("workflow error"));
            }
        }
        return new RunResult(null, null);
    }
}

/// <summary>The child process in Demo 3. Same code a Kubernetes pod / Windows service would run.</summary>
public static class Worker
{
    public static async Task<int> RunAsync(string workDir, string crashAt)
    {
        string tag = $"   [worker pid {Environment.ProcessId}]";
        var ledger = new Ledger(Path.Combine(workDir, "ledger.txt"));
        var pipeline = new OrderPipeline(ledger, afterEffect: step =>
        {
            if (step != crashAt) return;
            Ui.Warn($"{tag} 💥 node lost right after '{step}' (before the checkpoint was written)");
            Environment.FailFast($"Simulated node loss after {step}");
        });

        using var store = new FileSystemJsonCheckpointStore(Directory.CreateDirectory(Path.Combine(workDir, "checkpoints")));
        CheckpointManager manager = CheckpointManager.CreateJson(store);

        // "Where was I?" — the only state a restarted worker needs is the session id.
        CheckpointInfo? latest = await manager.GetLatestCheckpointAsync("order-1001");
        Ui.Info(latest is null
            ? $"{tag} no checkpoint found — starting order #1001"
            : $"{tag} found checkpoint {latest.CheckpointId[..8]} — resuming order #1001");

        await using StreamingRun run = latest is null
            ? await InProcessExecution.RunStreamingAsync(pipeline.Build(), OrderPipeline.SampleOrder, manager, "order-1001")
            : await InProcessExecution.ResumeStreamingAsync(pipeline.Build(), latest, manager);

        RunResult result = await RunResult.WatchAsync(run);
        Ui.Info($"{tag} {result}");
        return result.Succeeded ? 0 : 2;
    }
}

/// <summary>A clean temp folder per demo (deleted afterwards).</summary>
public sealed class WorkDir : IDisposable
{
    public string Root { get; }

    public WorkDir(string name)
    {
        Root = Path.Combine(Path.GetTempPath(), "maf-crash-recovery", name);
        if (System.IO.Directory.Exists(Root)) System.IO.Directory.Delete(Root, recursive: true);
        System.IO.Directory.CreateDirectory(Root);
    }

    public string File(string name) => Path.Combine(Root, name);

    public DirectoryInfo Directory(string name) => System.IO.Directory.CreateDirectory(Path.Combine(Root, name));

    public void Dispose()
    {
        try { System.IO.Directory.Delete(Root, recursive: true); } catch (IOException) { }
    }
}
