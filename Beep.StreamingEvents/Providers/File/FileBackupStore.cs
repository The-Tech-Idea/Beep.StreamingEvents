using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Providers.File;

/// <summary>
/// File-based <see cref="IBackupStore"/> that persists each backup record as a JSON file.
/// Layout: <c>{dataDir}/backups/{backupId}.json</c>
/// Thread-safe: individual file writes use atomic rename via a .tmp intermediate.
/// </summary>
public sealed class FileBackupStore : IBackupStore
{
    private readonly string _dir;
    private static readonly JsonSerializerOptions s_json = new() { WriteIndented = true };

    /// <summary>Initializes the store using a Beep stream config file for the data directory.</summary>
    public FileBackupStore(BeepStreamConfigFile config)
    {
        var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
        _dir = Path.Combine(root, "backups");
        Directory.CreateDirectory(_dir);
    }

    /// <summary>Initializes the store with an explicit data directory path.</summary>
    public FileBackupStore(string dataDir)
    {
        _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "backups");
        Directory.CreateDirectory(_dir);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<BackupInfoDto>> ListAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var files  = Directory.GetFiles(_dir, "*.json");
        var result = new List<BackupInfoDto>(files.Length);

        foreach (var path in files)
        {
            ct.ThrowIfCancellationRequested();
            var entry = await ReadAsync(path, ct).ConfigureAwait(false);
            if (entry is not null)
                result.Add(entry);
        }

        return result.OrderByDescending(e => e.Timestamp).ToList();
    }

    /// <inheritdoc/>
    public async Task<BackupInfoDto> CreateAsync(BackupInfoDto entry, CancellationToken ct = default)
    {
        if (entry is null) throw new ArgumentNullException(nameof(entry));
        ct.ThrowIfCancellationRequested();
        await WriteAsync(entry, ct).ConfigureAwait(false);
        return entry;
    }

    /// <inheritdoc/>
    public async Task<BackupInfoDto?> GetAsync(string backupId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(backupId)) throw new ArgumentNullException(nameof(backupId));
        ct.ThrowIfCancellationRequested();

        var path = FilePath(backupId);
        return System.IO.File.Exists(path) ? await ReadAsync(path, ct).ConfigureAwait(false) : null;
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteAsync(string backupId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(backupId)) throw new ArgumentNullException(nameof(backupId));
        ct.ThrowIfCancellationRequested();

        var path = FilePath(backupId);
        if (!System.IO.File.Exists(path))
            return false;

        System.IO.File.Delete(path);
        return true;
    }

    /// <inheritdoc/>
    public async Task UpdateStatusAsync(string backupId, string status, CancellationToken ct = default)
    {
        var existing = await GetAsync(backupId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Backup '{backupId}' not found.");

        // BackupInfoDto is immutable; create a new record with updated status.
        var updated = existing with { Status = status };
        await WriteAsync(updated, ct).ConfigureAwait(false);
    }

    // ─────────────────────────────────────────────────────────────────────
    private string FilePath(string backupId)
        => Path.Combine(_dir, $"{Sanitize(backupId)}.json");

    private async Task WriteAsync(BackupInfoDto entry, CancellationToken ct)
    {
        var path = FilePath(entry.BackupId);
        var tmp  = path + ".tmp";

        await using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            await JsonSerializer.SerializeAsync(stream, entry, s_json, ct).ConfigureAwait(false);

        System.IO.File.Move(tmp, path, overwrite: true);
    }

    private static async Task<BackupInfoDto?> ReadAsync(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        return await JsonSerializer.DeserializeAsync<BackupInfoDto>(stream, s_json, ct).ConfigureAwait(false);
    }

    private static string Sanitize(string id)
        => string.Join("_", id.Split(Path.GetInvalidFileNameChars()));
}
