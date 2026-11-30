using System.Security.Cryptography;
using System.Text;
using Grpc.Core;
using Microsoft.Extensions.AI;
using OllamaSharp;
using Qdrant.Client;
using Qdrant.Client.Grpc;

namespace MafLearning.Shared;

public sealed record KnowledgeDocument(string Id, string Source, string Title, string Link, string Text);
public sealed record KnowledgeHit(KnowledgeDocument Document, float Score);

/// <summary>Persistent retrieval: Ollama embeds text; Qdrant stores, filters, and ranks vectors.</summary>
public sealed class QdrantKnowledgeStore : IDisposable
{
    private readonly QdrantClient _client;
    private readonly IEmbeddingGenerator<string, Embedding<float>> _embedder;
    private readonly RetrievalSettings _settings;

    public string CollectionName { get; }
    public int Dimensions => _settings.Dimensions;

    public QdrantKnowledgeStore(RetrievalSettings settings, string lesson)
    {
        if (string.IsNullOrWhiteSpace(lesson) || lesson.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            throw new ArgumentException("Use letters, digits, or underscores for the lesson name.", nameof(lesson));

        _settings = settings;
        // Same-dimensional vectors from different models must never share an index.
        string fingerprint = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes($"{settings.EmbeddingEndpoint}|{settings.EmbeddingModel}|{settings.Dimensions}")))[..12].ToLowerInvariant();
        CollectionName = $"{settings.CollectionPrefix}_{lesson}_{fingerprint}";
        _client = new QdrantClient(settings.QdrantEndpoint, settings.QdrantApiKey, grpcTimeout: TimeSpan.FromSeconds(30));
        _embedder = new OllamaApiClient(settings.EmbeddingEndpoint, settings.EmbeddingModel);
    }

    public async Task EnsureCollectionAsync(CancellationToken cancellationToken = default)
    {
        if (!await _client.CollectionExistsAsync(CollectionName, cancellationToken))
        {
            try
            {
                await _client.CreateCollectionAsync(CollectionName,
                    new VectorParams { Size = (ulong)Dimensions, Distance = Distance.Cosine },
                    cancellationToken: cancellationToken);
            }
            catch (RpcException exception) when (exception.StatusCode == StatusCode.AlreadyExists)
            {
                // Another instance may have created it after the existence check.
            }
        }

        CollectionInfo info = await _client.GetCollectionInfoAsync(CollectionName, cancellationToken);
        VectorParams? vectors = info.Config?.Params?.VectorsConfig?.Params;
        if (vectors is null || vectors.Size != (ulong)Dimensions || vectors.Distance != Distance.Cosine)
            throw new InvalidOperationException($"Collection {CollectionName} has an incompatible vector schema. Use a new collection prefix; existing data is not deleted.");

        await _client.CreatePayloadIndexAsync(CollectionName, "source", PayloadSchemaType.Keyword,
            wait: true, cancellationToken: cancellationToken);
    }

    public async Task UpsertAsync(IReadOnlyList<KnowledgeDocument> documents, CancellationToken cancellationToken = default)
    {
        if (documents.Count == 0) throw new ArgumentException("Supply at least one document.", nameof(documents));
        if (documents.Any(d => string.IsNullOrWhiteSpace(d.Id) || string.IsNullOrWhiteSpace(d.Source) ||
                               string.IsNullOrWhiteSpace(d.Title) || string.IsNullOrWhiteSpace(d.Text)))
            throw new ArgumentException("Documents require an id, source, title, and text.", nameof(documents));
        if (documents.Select(d => (d.Source, d.Id)).Distinct().Count() != documents.Count)
            throw new ArgumentException("Document ids must be unique within a source.", nameof(documents));

        foreach (KnowledgeDocument[] batch in documents.Chunk(32))
        {
            var embeddings = await _embedder.GenerateAsync(
                batch.Select(d => $"{d.Title}: {d.Text}"), cancellationToken: cancellationToken);
            if (embeddings.Count != batch.Length)
                throw new InvalidOperationException("The embedding service returned an unexpected number of vectors.");

            var points = new List<PointStruct>(batch.Length);
            for (int i = 0; i < batch.Length; i++)
            {
                KnowledgeDocument document = batch[i];
                ValidateVector(embeddings[i].Vector);
                points.Add(new PointStruct
                {
                    Id = DocumentId(document),
                    Vectors = embeddings[i].Vector.ToArray(),
                    Payload =
                    {
                        ["id"] = document.Id,
                        ["source"] = document.Source,
                        ["title"] = document.Title,
                        ["link"] = document.Link,
                        ["text"] = document.Text
                    }
                });
            }
            // Stable point ids update existing chunks; rerunning does not duplicate or wipe data.
            await _client.UpsertAsync(CollectionName, points, wait: true, cancellationToken: cancellationToken);
        }
    }

    public async Task<IReadOnlyList<KnowledgeHit>> SearchAsync(
        string query, string source, int top = 3, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(top, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(top, 100);

        ReadOnlyMemory<float> vector = await _embedder.GenerateVectorAsync(query, cancellationToken: cancellationToken);
        ValidateVector(vector);
        IReadOnlyList<ScoredPoint> hits = await _client.QueryAsync(
            collectionName: CollectionName,
            query: vector.ToArray(),
            filter: new Filter
            {
                Must = { new Condition { Field = new FieldCondition { Key = "source", Match = new Match { Keyword = source } } } }
            },
            limit: (ulong)top,
            payloadSelector: true,
            cancellationToken: cancellationToken);

        return hits.Select(hit => new KnowledgeHit(new KnowledgeDocument(
            hit.Payload["id"].StringValue, hit.Payload["source"].StringValue,
            hit.Payload["title"].StringValue, hit.Payload["link"].StringValue,
            hit.Payload["text"].StringValue), hit.Score)).ToArray();
    }

    public Task<ulong> CountAsync(CancellationToken cancellationToken = default) =>
        _client.CountAsync(CollectionName, exact: true, cancellationToken: cancellationToken);

    private void ValidateVector(ReadOnlyMemory<float> vector)
    {
        if (vector.Length != Dimensions)
            throw new InvalidOperationException($"Expected {Dimensions} finite embedding values. Check the embedding model and dimensions in retrievalsettings.json.");
        foreach (float value in vector.Span)
            if (!float.IsFinite(value)) throw new InvalidOperationException("The embedding service returned a non-finite vector value.");
    }

    private static PointId DocumentId(KnowledgeDocument document) => new()
    {
        Uuid = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{document.Source}\n{document.Id}")).AsSpan(0, 16)).ToString()
    };

    public void Dispose()
    {
        _embedder.Dispose();
        _client.Dispose();
    }
}
