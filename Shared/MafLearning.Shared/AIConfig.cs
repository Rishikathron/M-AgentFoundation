using Microsoft.Extensions.Configuration;

namespace MafLearning.Shared;

/// <summary>
/// Endpoint, model and API key for every lesson.
/// Load order (later wins):
///   1. MafStarterChat/appsettings.json (section "AI") - non-secret defaults only, never the key
///   2. User secrets of MafStarterChat - where the API key lives on a dev machine
///   3. Environment variables: OPENROUTER_API_KEY, AI__Endpoint, AI__Model, AI__EmbeddingModel, AI__FallbackModel, AI__VisionModel
/// Set the key once for all lessons:
///   dotnet user-secrets set OPENROUTER_API_KEY "&lt;key&gt;" --project MafStarterChat
/// </summary>
public sealed record AIConfig(Uri Endpoint, string Model, string EmbeddingModel, string ApiKey, string FallbackModel, string VisionModel)
{
    // Same id as MafStarterChat.csproj, so the starter chat and every lesson share one secret store.
    public const string UserSecretsId = "MafStarterChat-2d5a5a51-5643-4739-8ee8-bbd0369fc21c";

    // Free OpenRouter embedding model, used only by the RAG lessons.
    private const string DefaultEmbeddingModel = "nvidia/nemotron-3.5-embed-1b:free";
    // Second provider/model used by the reliability, gateway and capstone lessons when the primary fails.
    private const string DefaultFallbackModel = "nvidia/nemotron-3.5-lightning:free";
    // Image-capable model for the multimodal lesson.
    private const string DefaultVisionModel = "google/gemma-4-31b-it:free";

    public static AIConfig Load()
    {
        IConfiguration config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .AddUserSecrets(UserSecretsId)
            .AddEnvironmentVariables()
            .Build();

        string? endpoint = config["AI:Endpoint"];
        string? model = config["AI:Model"];
        string? apiKey = config["OPENROUTER_API_KEY"] ?? config["AI:OPENROUTER_API_KEY"];

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("AI:Endpoint must be an absolute HTTPS URL.");
        if (string.IsNullOrWhiteSpace(model))
            throw new InvalidOperationException("AI:Model is missing.");
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException(
                "OPENROUTER_API_KEY is not set. Run: dotnet user-secrets set OPENROUTER_API_KEY \"<key>\" --project MafStarterChat " +
                "(or set the OPENROUTER_API_KEY environment variable). Never put the key in appsettings.json.");

        return new AIConfig(uri, model.Trim(), config["AI:EmbeddingModel"] ?? DefaultEmbeddingModel, apiKey.Trim(),
            config["AI:FallbackModel"] ?? DefaultFallbackModel, config["AI:VisionModel"] ?? DefaultVisionModel);
    }
}
