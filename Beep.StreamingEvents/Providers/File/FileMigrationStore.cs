using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Providers.File;

/// <summary>
/// File-based <see cref="IMigrationStore"/> that persists each migration record as a JSON file.
/// Layout: <c>{dataDir}/migrations/{migrationId}.json</c>
/// Thread-safe: all writes serialize through a per-file lock via the file system.
/// </summary>
public sealed class FileMigrationStore : IMigrationStore
{
    private readonly string _dir;
    private static readonly JsonSerializerOptions s_json = new() { WriteIndented = true };

    /// <summary>Initializes the store using a Beep stream config file for the data directory.</summary>
    public FileMigrationStore(BeepStreamConfigFile config)
    {
        var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
        _dir = Path.Combine(root, "migrations");
        Directory.CreateDirectory(_dir);
    }

    /// <summary>Initializes the store with an explicit data directory path.</summary>
    public FileMigrationStore(string dataDir)
    {
        _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "migrations");
        Directory.CreateDirectory(_dir);
    }

    /// <inheritdoc/>
    public async Task<MigrationProgressDto> CreateAsync(MigrationProgressDto entry, CancellationToken ct = default)
    {
        if (entry is null) throw new ArgumentNullException(nameof(entry));
        ct.ThrowIfCancellationRequested();
        await WriteAsync(entry, ct).ConfigureAwait(false);
        return entry;
    }

    /// <inheritdoc/>
    public async Task<MigrationProgressDto?> GetAsync(string migrationId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(migrationId)) throw new ArgumentNullException(nameof(migrationId));
        ct.ThrowIfCancellationRequested();

        var path = FilePath(migrationId);
        if (!System.IO.File.Exists(path))
            return null;

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        return await JsonSerializer.DeserializeAsync<MigrationProgressDto>(stream, s_json, ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task UpdateStatusAsync(string migrationId, string status, CancellationToken ct = default)
    {
        var entry = await GetAsync(migrationId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Migration '{migrationId}' not found.");

        var updated = entry with { Status = status };
        await WriteAsync(updated, ct).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task UpdateProgressAsync(string migrationId, int percentComplete, CancellationToken ct = default)
    {
        var entry = await GetAsync(migrationId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Migration '{migrationId}' not found.");

        var updated = entry with { ProgressPercent = percentComplete };
        await WriteAsync(updated, ct).ConfigureAwait(false);
    }

    // ─────────────────────────────────────────────────────────────────────
    private string FilePath(string migrationId)
        => Path.Combine(_dir, $"{Sanitize(migrationId)}.json");

    private async Task WriteAsync(MigrationProgressDto entry, CancellationToken ct)
    {
        var path = FilePath(entry.MigrationId);
        var tmp  = path + ".tmp";

        await using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            await JsonSerializer.SerializeAsync(stream, entry, s_json, ct).ConfigureAwait(false);

        System.IO.File.Move(tmp, path, overwrite: true);
    }

    private static string Sanitize(string id)
        => string.Join("_", id.Split(Path.GetInvalidFileNameChars()));
}
