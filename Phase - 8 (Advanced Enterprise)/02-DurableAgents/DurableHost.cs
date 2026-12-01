using System.Text.RegularExpressions;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.DurableTask;
using Microsoft.DurableTask;
using Microsoft.DurableTask.Client.AzureManaged;
using Microsoft.DurableTask.Worker;
using Microsoft.DurableTask.Worker.AzureManaged;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

/// <summary>
/// One "worker process": a generic host that connects to the Durable Task Scheduler,
/// hosts durable agents and (optionally) orchestrations + activities.
/// In production this is your ASP.NET Core app / container / Azure Functions app.
/// </summary>
public static class DurableHost
{
    public static async Task<IHost> StartAsync(Action<DurableAgentsOptions> agents, Action<DurableTaskRegistry>? tasks = null)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Logging.SetMinimumLevel(LogLevel.Error);
        string connectionString = LocalInfra.DurableTaskSchedulerConnectionString;

        builder.Services.ConfigureDurableAgents(
            agents,
            workerBuilder: worker =>
            {
                worker.UseDurableTaskScheduler(connectionString);
                if (tasks is not null) worker.AddTasks(tasks);
            },
            clientBuilder: client => client.UseDurableTaskScheduler(connectionString));

        IHost host = builder.Build();
        await host.StartAsync();
        return host;
    }
}

/// <summary>
/// Offline "LLMs" keep the durable mechanics deterministic. Pass <c>live: true</c>
/// to run the same agent roles on the configured model.
/// </summary>
public static partial class Agents
{
    public static AIAgent Concierge(bool live = false) => live
        ? CreateLive("Concierge", "You are a helpful travel concierge. Remember details only from this conversation.")
        : Fake(messages =>
        {
            var users = messages.Where(m => m.Role == ChatRole.User).Select(m => m.Text).ToList();
            string last = users[^1];
            string? name = users.Select(t => NameRegex().Match(t)).Where(m => m.Success).Select(m => m.Groups[1].Value).LastOrDefault();

            if (last.Contains("my name", StringComparison.OrdinalIgnoreCase) && last.TrimEnd().EndsWith('?'))
                return name is null
                    ? "I don't know your name yet."
                    : $"Your name is {name}. (I can see {users.Count - 1} earlier message(s) from you in this durable session.)";
            return name is null ? "Hello! How can I help?" : $"Nice to meet you, {name}! I'll remember that.";
        }).AsAIAgent(name: "Concierge", instructions: "You are a helpful travel concierge.");

    public static AIAgent Writer(bool live = false) => live
        ? CreateLive("Writer", "Write a concise, engaging blog post about the requested topic.")
        : Fake(messages =>
        {
            string topic = messages.Last(m => m.Role == ChatRole.User).Text.Split("about ")[^1];
            return $"DRAFT: {topic} let your agents survive crashes, restarts and week-long approvals.";
        }).AsAIAgent(name: "Writer", instructions: "Write short blog posts.");

    public static AIAgent Editor(bool live = false) => live
        ? CreateLive("Editor", "Edit the supplied draft for clarity and correctness. Return only the revised draft.")
        : Fake(messages =>
        {
            string draft = messages.Last(m => m.Role == ChatRole.User).Text.Replace("DRAFT: ", "");
            return $"FINAL: {char.ToUpperInvariant(draft[0])}{draft[1..]} ✍ (edited for clarity)";
        }).AsAIAgent(name: "Editor", instructions: "Edit posts for clarity.");

    public static AIAgent Reviewer(string name, bool live = false) => live
        ? CreateLive(name, $"Review code from the perspective of {name}. Report only concrete, actionable findings; do not claim certainty without evidence.")
        : Fake(messages =>
        {
            string code = messages.Last(m => m.Role == ChatRole.User).Text;
            return name switch
            {
                "SecurityReviewer" when code.Contains("+ id") => $"[{name}] ✘ SQL injection — use parameters.",
                "PerformanceReviewer" when code.Contains("SELECT *") => $"[{name}] ⚠ SELECT * — fetch only needed columns.",
                _ => $"[{name}] ✔ looks fine.",
            };
        }).AsAIAgent(name: name, instructions: "Review code.");

    private static ScriptedChatClient Fake(Func<IReadOnlyList<ChatMessage>, string> reply) =>
        new((messages, _) => ScriptedChatClient.Reply(reply(messages)));

    private static AIAgent CreateLive(string name, string instructions) =>
        AIClients.CreateChatClient().AsAIAgent(name: name, instructions: instructions);

    [GeneratedRegex(@"(?:my name is|I'm)\s+(\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex NameRegex();
}
