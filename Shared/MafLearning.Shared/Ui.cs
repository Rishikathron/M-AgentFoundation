namespace MafLearning.Shared;

/// <summary>Tiny console helpers so every lesson's output looks the same.</summary>
public static class Ui
{
    public static void Title(string title)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine();
        Console.WriteLine(new string('█', title.Length + 4));
        Console.WriteLine($"  {title}");
        Console.WriteLine(new string('█', title.Length + 4));
        Console.WriteLine($"Model: {AIClients.Config.Model}   |   response cache: {(AIClients.CacheEnabled ? "ON (.maf-cache, set MAF_NO_CACHE=1 to disable)" : "OFF")}");
    }

    public static void Demo(string name)
    {
        Console.WriteLine();
        Console.WriteLine($"═══ {name} {new string('═', Math.Max(3, 60 - name.Length))}");
    }

    public static void User(string text) => Write("👤 User", text, ConsoleColor.Cyan);
    public static void Agent(string name, string text) => Write($"🤖 {name}", text, ConsoleColor.Green);
    public static void Info(string text) => Write("ℹ", text, ConsoleColor.DarkGray);
    public static void Warn(string text) => Write("⚠", text, ConsoleColor.Yellow);

    /// <summary>Prints every tool call / tool result found in a response, so you can SEE the agent loop.</summary>
    public static void ToolTrace(IEnumerable<Microsoft.Extensions.AI.ChatMessage> messages)
    {
        foreach (var content in messages.SelectMany(m => m.Contents))
        {
            switch (content)
            {
                case Microsoft.Extensions.AI.FunctionCallContent call:
                    Write("🔧 call", $"{call.Name}({string.Join(", ", (call.Arguments ?? new Dictionary<string, object?>()).Select(a => $"{a.Key}={a.Value}"))})", ConsoleColor.Magenta);
                    break;
                case Microsoft.Extensions.AI.FunctionResultContent result:
                    Write("📦 result", $"{result.Result}", ConsoleColor.DarkMagenta);
                    break;
            }
        }
    }

    private static void Write(string label, string text, ConsoleColor color)
    {
        Console.ForegroundColor = color;
        Console.Write($"{label}: ");
        Console.ResetColor();
        Console.WriteLine(text);
    }

    /// <summary>
    /// Runs every demo of a lesson. A failure in one demo is reported and the next one still runs,
    /// so one flaky model answer does not hide the rest of the lesson. Exit code is 1 if any demo failed.
    /// </summary>
    public static async Task RunDemosAsync(params (string Name, Func<Task> Run)[] demos)
    {
        int failed = 0;
        foreach (var (name, run) in demos)
        {
            Demo(name);
            try { await run(); }
            catch (Exception ex)
            {
                failed++;
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"✖ Demo failed: {ex.GetType().Name}: {FirstLine(ex.Message)}");
                Console.ResetColor();
            }
        }

        Console.WriteLine();
        Console.WriteLine(failed == 0 ? "✔ All demos completed." : $"✖ {failed} demo(s) failed.");
        Environment.ExitCode = failed == 0 ? 0 : 1;
    }

    private static string FirstLine(string text)
    {
        string line = text.Split('\n')[0].Trim();
        return line.Length > 300 ? line[..300] + "…" : line;
    }
}
