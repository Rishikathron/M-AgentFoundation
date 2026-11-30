// ╔══════════════════════════════════════════════════════════════════════════════╗
// ║  PHASE 1 · 05 — STRUCTURED OUTPUT                                              ║
// ╠══════════════════════════════════════════════════════════════════════════════╣
// ║  WHAT YOU ALREADY KNOW (Semantic Kernel)                                       ║
// ║    new OpenAIPromptExecutionSettings { ResponseFormat = typeof(MyType) }       ║
// ║    then JsonSerializer.Deserialize<MyType>(result.ToString()).                ║
// ║                                                                              ║
// ║  WHAT CHANGES IN MAF                                                          ║
// ║    • agent.RunAsync<T>(...) does it all: builds the JSON schema from T,       ║
// ║      asks the model for JSON, deserializes → response.Result is a T.          ║
// ║    • Works with records, nested types, enums, arrays.                         ║
// ║    • [Description] on properties becomes part of the schema (= better data).  ║
// ║                                                                              ║
// ║  DEMOS                                                                        ║
// ║    1. The JSON schema MAF generates from a C# type (no model call)            ║
// ║    2. Extract a typed, nested object from free text with RunAsync<T>          ║
// ╚══════════════════════════════════════════════════════════════════════════════╝
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using MafLearning.Shared;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

Ui.Title("Phase 1 · 05 — Structured output");

await Ui.RunDemosAsync(
    ("Demo 1: The schema generated from a C# type", ShowSchemaAsync),
    ("Demo 2: RunAsync<T> — typed extraction", ExtractAsync));

Task ShowSchemaAsync()
{
    // This is (roughly) what is sent to the model as response_format.
    JsonElement schema = AIJsonUtilities.CreateJsonSchema(typeof(JobPosting));
    Ui.Info(schema.GetRawText());
    return Task.CompletedTask;
}

async Task ExtractAsync()
{
    AIAgent extractor = AIClients.CreateChatClient().AsAIAgent(
        name: "Extractor",
        instructions: "Extract structured data from job postings. Use only facts present in the text. " +
                      "Reply with minified JSON on a single line (no indentation).");

    const string posting = """
        Contoso is hiring a Senior .NET Developer in Bengaluru (hybrid, 3 days in office).
        You need 5+ years of C#, ASP.NET Core and Azure. Bonus: experience with AI agents.
        Salary: 30-40 LPA. Apply before 30 June.
        """;
    Ui.User(posting.Trim());

    // RunAsync<T>: the result is already deserialized.
    // Production tip: structured output is NOT guaranteed (small models sometimes emit broken JSON),
    // so validate and retry once with a slightly different temperature.
    JobPosting job;
    try
    {
        AgentResponse<JobPosting> response = await extractor.RunAsync<JobPosting>(posting);
        job = response.Result;
    }
    catch (JsonException ex)
    {
        Ui.Warn($"Model returned invalid JSON ({ex.Message.Split('.')[0]}). Retrying once…");
        var retry = new ChatClientAgentRunOptions(new ChatOptions { Temperature = 0.3f });
        AgentResponse<JobPosting> response = await extractor.RunAsync<JobPosting>(posting, options: retry);
        job = response.Result;
    }

    Ui.Agent(extractor.Name!, "typed result ↓");
    Ui.Info($"Title      : {job.Title}");
    Ui.Info($"Company    : {job.Company}");
    Ui.Info($"Location   : {job.Location.City} ({job.Location.WorkMode})");
    Ui.Info($"Skills     : {string.Join(", ", job.RequiredSkills)}");
    Ui.Info($"Experience : {job.MinYearsExperience}+ years");
    Ui.Info("As JSON    : " + JsonSerializer.Serialize(job));
}

// ── The target types. Nested records + enum + array are all supported. ──────────────
[Description("A job posting extracted from text.")]
public sealed record JobPosting(
    [property: Description("Job title")] string Title,
    [property: Description("Hiring company")] string Company,
    Location Location,
    [property: Description("Required technical skills, short names")] string[] RequiredSkills,
    [property: Description("Minimum years of experience, 0 if not stated")] int MinYearsExperience);

public sealed record Location(string City, WorkMode WorkMode);

[JsonConverter(typeof(JsonStringEnumConverter<WorkMode>))]
public enum WorkMode { Onsite, Hybrid, Remote }
