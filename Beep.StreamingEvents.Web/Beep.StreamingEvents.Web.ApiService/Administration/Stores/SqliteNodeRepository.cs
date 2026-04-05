using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Beep.StreamingEvents.Web.ApiService.Administration.Db;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Web.ApiService.Administration.Stores;

/// <summary>
/// SQLite-backed implementation of both <see cref="INodeRepository"/> and
/// <see cref="INodeRegistry"/>. All reads and writes go directly to the SQLite
/// database — there is no in-memory cache.
/// </summary>
public sealed class SqliteNodeRepository : INodeRepository, INodeRegistry
{
    private readonly IAdminDbContext _db;
    private readonly ILogger<SqliteNodeRepository> _logger;
    private int _initialized; // 0 = schema not yet created, 1 = ready

    public SqliteNodeRepository(IAdminDbContext db, ILogger<SqliteNodeRepository> logger)
    {
        _db     = db;
        _logger = logger;
    }

    // ══════════════════════════════════════════════════════════════════════════
    // INodeRepository — lifecycle
    // ══════════════════════════════════════════════════════════════════════════

    public async Task EnsureInitializedAsync(CancellationToken ct = default)
    {
        if (Interlocked.Exchange(ref _initialized, 1) == 1) return;
        await _db.EnsureCreatedAsync(ct).ConfigureAwait(false);
        var count = (await _db.ListNodesAsync(ct).ConfigureAwait(false)).Count;
        _logger.LogInformation("SqliteNodeRepository ready — {Count} node(s) in DB.", count);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // INodeRepository — probe settings
    // ══════════════════════════════════════════════════════════════════════════

    public int ProbeIntervalSeconds => 30;
    public int ProbeTimeoutSeconds  => 5;

    // ══════════════════════════════════════════════════════════════════════════
    // INodeRepository — node CRUD (all async, all go to DB)
    // ══════════════════════════════════════════════════════════════════════════

    public Task<IReadOnlyList<RemoteNodeInfo>> GetAllNodesAsync(CancellationToken ct = default)
        => _db.ListNodesAsync(ct);

    public Task<RemoteNodeInfo?> GetNodeAsync(string nodeId, CancellationToken ct = default)
        => _db.GetNodeByIdAsync(nodeId, ct);

    public Task UpsertNodeAsync(RemoteNodeInfo node, CancellationToken ct = default)
        => _db.UpsertNodeAsync(node, ct);

    public Task<bool> RemoveNodeAsync(string nodeId, CancellationToken ct = default)
        => _db.DeleteNodeAsync(nodeId, ct);

    public Task UpdateNodeStatusAsync(string nodeId, string status, int topicCount,
        TimeSpan uptime, CancellationToken ct = default)
        => Task.CompletedTask; // status is live-probed, not persisted

    public async Task<bool> NodeExistsAsync(string nodeId, CancellationToken ct = default)
        => await _db.GetNodeByIdAsync(nodeId, ct).ConfigureAwait(false) is not null;

    // ══════════════════════════════════════════════════════════════════════════
    // INodeRepository — per-node configuration
    // ══════════════════════════════════════════════════════════════════════════

    public string? GetNodeConfigPath(string nodeId) => null; // no filesystem path for SQLite

    public Task<NodeConfigRecord?> GetNodeConfigAsync(string nodeId, CancellationToken ct = default)
        => _db.GetNodeConfigAsync(nodeId, ct);

    public Task SaveNodeConfigAsync(string nodeId, NodeConfigRecord config, CancellationToken ct = default)
        => _db.SaveNodeConfigAsync(nodeId, config, ct);

    public Task<bool> RemoveNodeConfigAsync(string nodeId, bool archive = false,
        CancellationToken ct = default)
        => _db.DeleteNodeConfigAsync(nodeId, ct);

    // ══════════════════════════════════════════════════════════════════════════
    // INodeRegistry — sync surface, all backed by DB
    // ══════════════════════════════════════════════════════════════════════════

    public void Register(RemoteNodeInfo node)
        => _db.UpsertNodeAsync(node).GetAwaiter().GetResult();

    public bool Unregister(string nodeId)
        => _db.DeleteNodeAsync(nodeId).GetAwaiter().GetResult();

    public void UpdateStatus(string nodeId, string status, int topicCount, TimeSpan uptime)
    { } // ephemeral — no-op

    public RemoteNodeInfo? Get(string nodeId)
        => _db.GetNodeByIdAsync(nodeId).GetAwaiter().GetResult();

    public IReadOnlyList<RemoteNodeInfo> GetAll()
        => _db.ListNodesAsync().GetAwaiter().GetResult();

    public IReadOnlyList<RemoteNodeInfo> GetLeaders()
        => GetAll().Where(n => n.IsLeader).ToList();

    public IReadOnlyList<RemoteNodeInfo> GetOrphans()
        => GetAll().Where(n => !n.IsLeader && string.IsNullOrEmpty(n.LeaderUrl)).ToList();

    public bool Contains(string nodeId)
        => _db.GetNodeByIdAsync(nodeId).GetAwaiter().GetResult() is not null;

    public int Count
        => _db.ListNodesAsync().GetAwaiter().GetResult().Count;
}
