using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Infrastructure.Audit;

/// <summary>
/// Thread-safe in-memory backup metadata store.
/// </summary>
public sealed class InMemoryBackupStore : IBackupStore
{
    private readonly ConcurrentDictionary<string, BackupInfoDto> _backups = new();

    public Task<IReadOnlyList<BackupInfoDto>> ListAsync(CancellationToken ct = default)
    {
        IReadOnlyList<BackupInfoDto> list = _backups.Values
            .OrderByDescending(b => b.Timestamp)
            .ToList();

        return Task.FromResult(list);
    }

    public Task<BackupInfoDto> CreateAsync(BackupInfoDto entry, CancellationToken ct = default)
    {
        _backups[entry.BackupId] = entry;
        return Task.FromResult(entry);
    }

    public Task<BackupInfoDto?> GetAsync(string backupId, CancellationToken ct = default)
    {
        _backups.TryGetValue(backupId, out var found);
        return Task.FromResult(found);
    }

    public Task<bool> DeleteAsync(string backupId, CancellationToken ct = default)
    {
        var removed = _backups.TryRemove(backupId, out _);
        return Task.FromResult(removed);
    }

    public Task UpdateStatusAsync(string backupId, string status, CancellationToken ct = default)
    {
        if (_backups.TryGetValue(backupId, out var existing))
            _backups[backupId] = existing with { Status = status };

        return Task.CompletedTask;
    }
}
