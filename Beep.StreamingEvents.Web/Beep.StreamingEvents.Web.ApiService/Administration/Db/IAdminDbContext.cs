using Beep.StreamingEvents.Web.ApiService.Administration.Models;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.ApiService.Administration.Db;

/// <summary>
/// Abstraction over the admin persistence back-end (SQLite or JSON).
/// All write operations are idempotent or explicitly described otherwise.
/// </summary>
public interface IAdminDbContext
{
    // ── Lifecycle ──────────────────────────────────────────────────────────────

    /// <summary>Ensures the schema exists. Safe to call multiple times; runs DDL only on first call.</summary>
    Task EnsureCreatedAsync(CancellationToken ct = default);

    // ── Setup state ────────────────────────────────────────────────────────────

    Task<AdminSetupState> GetSetupStateAsync(CancellationToken ct = default);
    Task SaveSetupStateAsync(AdminSetupState state, CancellationToken ct = default);

    // ── Admin users ────────────────────────────────────────────────────────────

    Task<AdminUser?>                GetUserByEmailAsync(string email, CancellationToken ct = default);
    Task<AdminUser?>                GetUserByIdAsync(string id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminUser>>  ListUsersAsync(CancellationToken ct = default);
    /// <summary>INSERT OR REPLACE — creates or fully overwrites the user row.</summary>
    Task UpsertUserAsync(AdminUser user, CancellationToken ct = default);
    Task DeleteUserAsync(string id, CancellationToken ct = default);

    // ── Refresh tokens ─────────────────────────────────────────────────────────

    Task<AdminRefreshToken?> GetRefreshTokenByHashAsync(string tokenHash, CancellationToken ct = default);
    Task SaveRefreshTokenAsync(AdminRefreshToken token, CancellationToken ct = default);
    Task RevokeRefreshTokenAsync(string tokenHash, CancellationToken ct = default);
    Task RevokeUserRefreshTokensAsync(string userId, CancellationToken ct = default);
    Task PurgeExpiredRefreshTokensAsync(CancellationToken ct = default);

    // ── API keys ───────────────────────────────────────────────────────────────

    Task<IReadOnlyList<ApiKeyDto>> ListApiKeysAsync(CancellationToken ct = default);
    Task<ApiKeyRecord?>            ValidateApiKeyAsync(string keyHash, CancellationToken ct = default);
    Task UpsertApiKeyAsync(string id, string name, string keyPrefix, string keyHash,
        IReadOnlyList<string> scopes, string? createdBy, DateTime createdAt,
        DateTime? expiresAt, CancellationToken ct = default);
    Task RevokeApiKeyAsync(string id, CancellationToken ct = default);

    // ── Audit log ──────────────────────────────────────────────────────────────

    Task AppendAuditLogAsync(AuditLogEntryDto entry, CancellationToken ct = default);
    Task<(IReadOnlyList<AuditLogEntryDto> Items, int TotalCount)> QueryAuditLogAsync(
        AuditLogFilter filter, int page, int pageSize, CancellationToken ct = default);
    Task<int>  CountAuditLogAsync(AuditLogFilter filter, CancellationToken ct = default);
    Task<int>  PruneAuditLogAsync(DateTime olderThan, CancellationToken ct = default);

    // ── Auth config ────────────────────────────────────────────────────────────

    Task<AuthConfigDto> GetAuthConfigAsync(CancellationToken ct = default);
    Task SaveAuthConfigAsync(AuthConfigDto config, CancellationToken ct = default);

    // ── Node registry ──────────────────────────────────────────────────────────

    /// <summary>Returns all persisted node registration records.</summary>
    Task<IReadOnlyList<TheTechIdea.Beep.StreamandEvents.RemoteNodeInfo>> ListNodesAsync(
        CancellationToken ct = default);

    /// <summary>Returns a single node record or <see langword="null"/> if not found.</summary>
    Task<TheTechIdea.Beep.StreamandEvents.RemoteNodeInfo?> GetNodeByIdAsync(
        string nodeId, CancellationToken ct = default);

    /// <summary>Insert or replace a node registration record (upsert).</summary>
    Task UpsertNodeAsync(TheTechIdea.Beep.StreamandEvents.RemoteNodeInfo node,
        CancellationToken ct = default);

    /// <summary>
    /// Deletes the node registration record.
    /// Returns <see langword="true"/> if a row was deleted.
    /// </summary>
    Task<bool> DeleteNodeAsync(string nodeId, CancellationToken ct = default);

    // ── Node configurations ────────────────────────────────────────────────────

    /// <summary>Returns the typed config record for the node, or null.</summary>
    Task<TheTechIdea.Beep.StreamandEvents.NodeConfigRecord?> GetNodeConfigAsync(
        string nodeId, CancellationToken ct = default);

    /// <summary>Persists the typed config record for the node (upsert).</summary>
    Task SaveNodeConfigAsync(string nodeId,
        TheTechIdea.Beep.StreamandEvents.NodeConfigRecord config,
        CancellationToken ct = default);

    /// <summary>
    /// Deletes the node config record.
    /// Returns <see langword="true"/> if a row was deleted.
    /// </summary>
    Task<bool> DeleteNodeConfigAsync(string nodeId, CancellationToken ct = default);
}
