namespace MafLearning.Shared;

/// <summary>
/// Addresses of the local infrastructure used by the production-style lessons (all run in Docker):
///
///   docker run -d --name maf-redis -p 6379:6379 redis:7-alpine
///   docker run -d --name maf-dts   -p 8080:8080 -p 8082:8082 mcr.microsoft.com/dts/dts-emulator:latest
///   (Qdrant is already used by Phase 3 — see retrievalsettings.json)
///
/// Override with environment variables:
///   Redis__ConnectionString            (default localhost:6379)
///   DURABLE_TASK_SCHEDULER_CONNECTION_STRING
/// </summary>
public static class LocalInfra
{
    public static string RedisConnectionString =>
        Environment.GetEnvironmentVariable("Redis__ConnectionString") ?? "localhost:6379,abortConnect=false,connectTimeout=2000";

    public static string DurableTaskSchedulerConnectionString =>
        Environment.GetEnvironmentVariable("DURABLE_TASK_SCHEDULER_CONNECTION_STRING")
        ?? "Endpoint=http://localhost:8080;TaskHub=default;Authentication=None";

    /// <summary>Quick TCP probe so a lesson can explain what to start instead of hanging.</summary>
    public static async Task<bool> IsPortOpenAsync(string host, int port, int timeoutMs = 1500)
    {
        using var client = new System.Net.Sockets.TcpClient();
        try
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            await client.ConnectAsync(host, port, cts.Token);
            return true;
        }
        catch { return false; }
    }

    /// <summary>Throws a friendly error with the exact docker command when a dependency is down.</summary>
    public static async Task RequireAsync(string name, string host, int port, string dockerCommand)
    {
        if (!await IsPortOpenAsync(host, port))
            throw new InvalidOperationException($"{name} is not reachable on {host}:{port}. Start it with:  {dockerCommand}");
    }

    public const string RedisDocker = "docker run -d --name maf-redis -p 6379:6379 redis:7-alpine";
    public const string DtsDocker = "docker run -d --name maf-dts -p 8080:8080 -p 8082:8082 mcr.microsoft.com/dts/dts-emulator:latest";
}
