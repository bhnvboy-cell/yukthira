using System.Diagnostics;

namespace YuktiraERP.Tests;

/// <summary>
/// Testcontainers-equivalent PostgreSQL harness that needs no NuGet package.
/// Prefers YUKTIRA_MIGRATION_TEST_CONNECTION; otherwise, when YUKTIRA_USE_DOCKER_POSTGRES=1 and
/// Docker is available, starts a disposable postgres:18 container and returns its connection.
/// </summary>
internal static class PostgresTestHarness
{
    private static readonly List<string> Containers = new();

    public static async Task<string?> GetConnectionStringAsync()
    {
        var configured = Environment.GetEnvironmentVariable("YUKTIRA_MIGRATION_TEST_CONNECTION");
        if (!string.IsNullOrWhiteSpace(configured))
            return configured;

        if (Environment.GetEnvironmentVariable("YUKTIRA_USE_DOCKER_POSTGRES") != "1")
            return null;

        if (!await RunAsync("docker", "version --format {{.Server.Version}}", 20000))
            return null;

        var name = $"yuktira-pg-{Guid.NewGuid():N}"[..24];
        var port = Random.Shared.Next(20000, 41000);
        var started = await RunAsync(
            "docker",
            $"run -d --name {name} -e POSTGRES_PASSWORD=postgres -e POSTGRES_USER=postgres -p {port}:5432 postgres:18",
            90000);
        if (!started) return null;

        Containers.Add(name);

        for (var attempt = 0; attempt < 60; attempt++)
        {
            if (await RunAsync("docker", $"exec {name} pg_isready -U postgres", 10000))
                return $"Host=localhost;Port={port};Database=postgres;Username=postgres;Password=postgres;Pooling=false";
            await Task.Delay(1000);
        }

        await DisposeAsync();
        return null;
    }

    public static async Task DisposeAsync()
    {
        foreach (var name in Containers.ToArray())
        {
            await RunAsync("docker", $"rm -f {name}", 30000);
        }
        Containers.Clear();
    }

    private static async Task<bool> RunAsync(string fileName, string arguments, int timeoutMs)
    {
        var psi = new ProcessStartInfo(fileName, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        try
        {
            using var process = Process.Start(psi);
            if (process == null) return false;
            using var cts = new CancellationTokenSource(timeoutMs);
            try
            {
                await process.WaitForExitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch { /* ignore */ }
                return false;
            }
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
