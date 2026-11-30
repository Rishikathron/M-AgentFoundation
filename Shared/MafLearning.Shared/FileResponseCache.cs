using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Distributed;

namespace MafLearning.Shared;

/// <summary>
/// A tiny disk-backed <see cref="IDistributedCache"/> used to cache model responses.
///
/// Why: the free OpenRouter tier allows ~50 requests/day. With this cache the FIRST run of a lesson
/// calls the model and every later run with the same prompt replays the stored answer for free.
/// It plugs into Microsoft.Extensions.AI's standard caching middleware:
///     chatClient.AsBuilder().UseDistributedCache(cache).Build()
/// Delete the ".maf-cache" folder (or set MAF_NO_CACHE=1) to force fresh model calls.
/// </summary>
public sealed class FileResponseCache(string directory) : IDistributedCache
{
    public string Directory { get; } = System.IO.Directory.CreateDirectory(directory).FullName;

    private string PathFor(string key) =>
        Path.Combine(Directory, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32] + ".json");

    public byte[]? Get(string key) => File.Exists(PathFor(key)) ? File.ReadAllBytes(PathFor(key)) : null;
    public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => Task.FromResult(Get(key));

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => File.WriteAllBytes(PathFor(key), value);
    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
    {
        Set(key, value, options);
        return Task.CompletedTask;
    }

    public void Refresh(string key) { }
    public Task RefreshAsync(string key, CancellationToken token = default) => Task.CompletedTask;

    public void Remove(string key) => File.Delete(PathFor(key));
    public Task RemoveAsync(string key, CancellationToken token = default)
    {
        Remove(key);
        return Task.CompletedTask;
    }

    /// <summary>Finds the repository root (folder holding Directory.Build.props) so all lessons share one cache.</summary>
    public static string DefaultDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")))
                return Path.Combine(dir.FullName, ".maf-cache");
        return Path.Combine(AppContext.BaseDirectory, ".maf-cache");
    }
}
