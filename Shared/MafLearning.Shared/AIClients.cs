using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;

namespace MafLearning.Shared;

/// <summary>
/// Creates the Microsoft.Extensions.AI clients that every agent is built on.
///
///   OpenAIClient (OpenAI SDK, pointed at OpenRouter)
///        ├─ GetChatClient(model).AsIChatClient()                 → IChatClient (chat / tools)
///        └─ GetEmbeddingClient(model).AsIEmbeddingGenerator()    → embeddings  (RAG)
///
/// In Semantic Kernel this is the job of builder.AddOpenAIChatCompletion(...).
/// In MAF there is no Kernel: you create an IChatClient and turn it into an agent.
/// </summary>
public static class AIClients
{
    public static AIConfig Config { get; } = AIConfig.Load();

    private static OpenAIClient CreateOpenAIClient()
    {
        if (string.IsNullOrWhiteSpace(Config.ApiKey))
        {
            throw new InvalidOperationException(
                "OPENROUTER_API_KEY is required for live model calls. Set it with user secrets or the environment variable.");
        }

        return new OpenAIClient(
            new ApiKeyCredential(Config.ApiKey),
            new OpenAIClientOptions { Endpoint = Config.Endpoint, NetworkTimeout = TimeSpan.FromMinutes(3) });
    }

    /// <summary>True unless MAF_NO_CACHE=1. See <see cref="FileResponseCache"/>.</summary>
    public static bool CacheEnabled { get; } = Environment.GetEnvironmentVariable("MAF_NO_CACHE") != "1";

    private static readonly Lazy<FileResponseCache> Cache = new(() => new FileResponseCache(FileResponseCache.DefaultDirectory()));

    /// <summary>
    /// Provider-neutral chat client for the configured model.
    /// It is wrapped in M.E.AI's caching middleware (the same pipeline idea as SK filters, but at the IChatClient level).
    /// </summary>
    public static IChatClient CreateChatClient(bool useCache = true) => CreateChatClient(Config.Model, useCache);

    /// <summary>Same as <see cref="CreateChatClient(bool)"/> but for a specific model id (fallback / vision lessons).</summary>
    public static IChatClient CreateChatClient(string model, bool useCache = true)
    {
        IChatClient client = CreateOpenAIClient().GetChatClient(model).AsIChatClient();
        if (!useCache || !CacheEnabled) return client;

        return client.AsBuilder()
            .UseDistributedCache(Cache.Value, c => c.CoalesceStreamingUpdates = false)
            .Build();
    }

    /// <summary>OpenAI-compatible embedding alternative. The Qdrant lessons use local Ollama embeddings instead.</summary>
    public static IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator()
    {
        var generator = CreateOpenAIClient().GetEmbeddingClient(Config.EmbeddingModel).AsIEmbeddingGenerator();
        if (!CacheEnabled) return generator;

        return generator.AsBuilder().UseDistributedCache(Cache.Value).Build();
    }
}
