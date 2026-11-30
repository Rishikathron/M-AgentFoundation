using Microsoft.Extensions.Configuration;

namespace MafStarterChat.Configuration;

public sealed class AISettings
{
    public required Uri Endpoint { get; init; }
    public required string Model { get; init; }
    public required string ApiKey { get; init; }

    public static AISettings FromConfiguration(IConfiguration configuration)
    {
        string? endpoint = configuration["AI:Endpoint"];
        string? model = configuration["AI:Model"];
        string? apiKey = configuration["OPENROUTER_API_KEY"] ?? configuration["AI:OPENROUTER_API_KEY"];

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? endpointUri) ||
            endpointUri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(endpointUri.UserInfo) ||
            !string.IsNullOrEmpty(endpointUri.Query) ||
            !string.IsNullOrEmpty(endpointUri.Fragment))
        {
            throw new InvalidOperationException("AI:Endpoint must be an absolute HTTPS URL without credentials, a query, or a fragment.");
        }

        if (string.IsNullOrWhiteSpace(model))
        {
            throw new InvalidOperationException("Set AI:Model to an OpenRouter model ID.");
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException("Set OPENROUTER_API_KEY as an environment variable or user secret, or AI:OPENROUTER_API_KEY in appsettings.json.");
        }

        return new AISettings { Endpoint = endpointUri, Model = model.Trim(), ApiKey = apiKey.Trim() };
    }
}