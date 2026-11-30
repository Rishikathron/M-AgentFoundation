using Microsoft.Extensions.Configuration;

namespace MafLearning.Shared;

public sealed record RetrievalSettings(
    Uri QdrantEndpoint,
    string CollectionPrefix,
    string? QdrantApiKey,
    Uri EmbeddingEndpoint,
    string EmbeddingModel,
    int Dimensions)
{
    public static RetrievalSettings Load()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("retrievalsettings.json", optional: false)
            .AddEnvironmentVariables()
            .Build();

        Uri qdrant = ReadEndpoint(configuration, "Qdrant:Endpoint");
        Uri embeddings = ReadEndpoint(configuration, "RetrievalEmbeddings:Endpoint");
        string prefix = configuration["Qdrant:CollectionPrefix"] ?? "";
        string model = configuration["RetrievalEmbeddings:Model"] ?? "";
        if (string.IsNullOrWhiteSpace(prefix) || prefix.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            throw new InvalidOperationException("Qdrant:CollectionPrefix must contain only letters, digits, or underscores.");
        if (string.IsNullOrWhiteSpace(model))
            throw new InvalidOperationException("RetrievalEmbeddings:Model is required.");
        if (!int.TryParse(configuration["RetrievalEmbeddings:Dimensions"], out int dimensions) || dimensions <= 0)
            throw new InvalidOperationException("RetrievalEmbeddings:Dimensions must be a positive integer.");

        return new(qdrant, prefix, configuration["Qdrant:ApiKey"], embeddings, model, dimensions);
    }

    private static Uri ReadEndpoint(IConfiguration configuration, string key)
    {
        if (!Uri.TryCreate(configuration[key], UriKind.Absolute, out Uri? endpoint) ||
            !(endpoint.Scheme == Uri.UriSchemeHttps || endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback) ||
            endpoint.AbsolutePath != "/" || !string.IsNullOrEmpty(endpoint.UserInfo) ||
            !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
        {
            throw new InvalidOperationException($"{key} must be an HTTPS origin (HTTP is allowed only on loopback).");
        }
        return endpoint;
    }
}
