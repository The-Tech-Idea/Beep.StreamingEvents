using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Config;

/// <summary>
/// Performs a quick round-trip connectivity test for a given storage provider and connection string.
/// Used by the wizard to validate credentials before writing the config file.
/// </summary>
public static class ConnectionTester
{
    public sealed record TestResult(bool Success, string Message);

    /// <summary>
    /// Tries to create the storage provider and call <see cref="IStreamStorageProvider.ListTopicsAsync"/>
    /// as the liveness probe.
    /// </summary>
    /// <param name="provider">Provider name (sqlite, litedb, postgres, sqlserver, redis, inmemory).</param>
    /// <param name="connectionString">Provider-specific connection string.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A <see cref="TestResult"/> indicating success or a user-readable error message.</returns>
    public static async Task<TestResult> TestAsync(
        string provider, string connectionString, CancellationToken ct = default)
    {
        IStreamStorageProvider? storage = null;
        try
        {
            storage = ResolveProvider(provider, connectionString);
            // A live round-trip — if the backend isn't reachable this throws.
            await storage.ListTopicsAsync(ct).ConfigureAwait(false);
            return new TestResult(true, $"{provider} connection OK");
        }
        catch (Exception ex)
        {
            return new TestResult(false, ex.Message);
        }
        finally
        {
            if (storage != null)
            {
                try { await storage.DisposeAsync().ConfigureAwait(false); }
                catch { /* best-effort */ }
            }
        }
    }

    /// <summary>
    /// Tests the connection and reports the result via the optional <paramref name="output"/> delegate.
    /// Returns <see langword="true"/> on success.
    /// </summary>
    public static async Task<bool> TestWithOutputAsync(
        string          provider,
        string          connectionString,
        Action<string>? output = null,
        CancellationToken ct   = default)
    {
        var result = await TestAsync(provider, connectionString, ct).ConfigureAwait(false);
        if (result.Success)
            output?.Invoke($"OK: {result.Message}");
        else
            output?.Invoke($"FAILED: {result.Message}");
        return result.Success;
    }

    // ── Internal: builds a transient provider the same way StorageSwitchCommand does ─
    private static IStreamStorageProvider ResolveProvider(string name, string connStr)
    {
        var cfg = new BeepStreamConfigFile();
        cfg.Set("storage.provider", name);
        if (!string.IsNullOrWhiteSpace(connStr))
        {
            var key = name switch
            {
                "sqlite"    => "storage.sqlite.connection.string",
                "litedb"    => "storage.litedb.connection.string",
                "postgres"  => "storage.postgres.connection.string",
                "sqlserver" => "storage.sqlserver.connection.string",
                "redis"     => "storage.redis.connection.string",
                _           => "storage.connection.string"
            };
            cfg.Set(key, connStr);
        }

        var opts = new BeepStreamingOptions { StorageProviderName = name };
        BeepStreaming.ResolveProviders(opts, cfg);

        return opts.StorageProvider
            ?? throw new InvalidOperationException($"No factory registered for storage provider '{name}'");
    }
}
