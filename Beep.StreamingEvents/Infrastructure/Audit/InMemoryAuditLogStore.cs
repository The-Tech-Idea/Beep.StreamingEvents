using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace TheTechIdea.Beep.StreamandEvents.Infrastructure.Audit;

/// <summary>
/// Thread-safe in-memory audit log store capped at <see cref="MaxEntries"/> entries.
/// </summary>
public sealed class InMemoryAuditLogStore : IAuditLogStore
{
    private const int MaxEntries = 10_000;

    private readonly ConcurrentQueue<AuditLogEntryDto> _entries = new();
    private readonly SemaphoreSlim _trimLock = new(1, 1);

    public async Task AppendAsync(AuditLogEntryDto entry, CancellationToken ct = default)
    {
        _entries.Enqueue(entry);

        if (_entries.Count > MaxEntries)
        {
            await _trimLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                while (_entries.Count > MaxEntries)
                    _entries.TryDequeue(out _);
            }
            finally
            {
                _trimLock.Release();
            }
        }
    }

    public Task<(IReadOnlyList<AuditLogEntryDto> Items, int TotalCount)> QueryAsync(
        AuditLogFilter filter, int page, int pageSize, CancellationToken ct = default)
    {
        var skip = (page - 1) * pageSize;
        var filtered = ApplyFilter(_entries, filter)
            .OrderByDescending(e => e.Timestamp)
            .ToList();

        var totalCount = filtered.Count;
        var items = filtered
            .Skip(skip)
            .Take(pageSize)
            .ToList();

        return Task.FromResult<(IReadOnlyList<AuditLogEntryDto>, int)>((items, totalCount));
    }

    public Task<int> CountAsync(AuditLogFilter filter, CancellationToken ct = default)
        => Task.FromResult(ApplyFilter(_entries, filter).Count());

    private static IEnumerable<AuditLogEntryDto> ApplyFilter(
        IEnumerable<AuditLogEntryDto> source, AuditLogFilter filter)
    {
        if (!string.IsNullOrWhiteSpace(filter.Principal))
            source = source.Where(e => e.Principal.Contains(filter.Principal, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(filter.Action))
            source = source.Where(e => e.Action.Contains(filter.Action, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(filter.Resource))
            source = source.Where(e => e.Resource.Contains(filter.Resource, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(filter.Result))
            source = source.Where(e => e.Result.Equals(filter.Result, StringComparison.OrdinalIgnoreCase));

        if (filter.From.HasValue)
            source = source.Where(e => e.Timestamp >= filter.From.Value);

        if (filter.To.HasValue)
            source = source.Where(e => e.Timestamp <= filter.To.Value);

        return source;
    }
}
