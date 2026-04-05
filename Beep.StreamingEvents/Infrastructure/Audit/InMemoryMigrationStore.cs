using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Infrastructure.Audit;

/// <summary>
/// Thread-safe in-memory migration progress store.
/// </summary>
public sealed class InMemoryMigrationStore : IMigrationStore
{
    private readonly ConcurrentDictionary<string, MigrationProgressDto> _migrations = new();

    public Task<MigrationProgressDto> CreateAsync(
        MigrationProgressDto entry, CancellationToken ct = default)
    {
        _migrations[entry.MigrationId] = entry;
        return Task.FromResult(entry);
    }

    public Task<MigrationProgressDto?> GetAsync(
        string migrationId, CancellationToken ct = default)
    {
        _migrations.TryGetValue(migrationId, out var found);
        return Task.FromResult(found);
    }

    public Task UpdateStatusAsync(
        string migrationId, string status, CancellationToken ct = default)
    {
        if (_migrations.TryGetValue(migrationId, out var existing))
            _migrations[migrationId] = existing with { Status = status };

        return Task.CompletedTask;
    }

    public Task UpdateProgressAsync(
        string migrationId, int percentComplete, CancellationToken ct = default)
    {
        if (_migrations.TryGetValue(migrationId, out var existing))
            _migrations[migrationId] = existing with { ProgressPercent = percentComplete };

        return Task.CompletedTask;
    }
}
