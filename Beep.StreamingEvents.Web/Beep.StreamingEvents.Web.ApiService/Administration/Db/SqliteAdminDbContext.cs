using System.Security.Cryptography;
using System.Text.Json;
using Beep.StreamingEvents.Web.ApiService.Administration.Models;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.ApiService.Administration.Db;

/// <summary>
/// SQLite-backed implementation of <see cref="IAdminDbContext"/>.
/// Uses ADO.NET directly (no EF Core) — all queries are parameterised.
/// Thread-safe: each call opens a short-lived connection from the pool.
/// </summary>
public sealed class SqliteAdminDbContext : IAdminDbContext
{
    private readonly string _connectionString;
    private readonly string _displayPath;
    private readonly ILogger<SqliteAdminDbContext> _logger;
    private int _schemaCreated; // 0 = not created, 1 = created

    public SqliteAdminDbContext(
        IOptions<AdminPersistenceOptions> options,
        ILogger<SqliteAdminDbContext> logger)
    {
        _logger = logger;
        var persistence = options.Value ?? new AdminPersistenceOptions();
        _displayPath = persistence.GetDefaultPath("sqlite");
        var path = persistence.ResolvePath("sqlite");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connectionString = $"Data Source={path};Mode=ReadWriteCreate;Cache=Shared";
        _logger.LogInformation("SQLite admin DB: {Path}", path);
    }

    // ── Schema bootstrap ────────────────────────────────────────────────────────

    public async Task EnsureCreatedAsync(CancellationToken ct = default)
    {
        if (Interlocked.Exchange(ref _schemaCreated, 1) == 1) return;

        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var tx   = (SqliteTransaction)await conn.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            await ExecAsync(conn, tx, """
                CREATE TABLE IF NOT EXISTS admin_setup_state (
                    id            TEXT PRIMARY KEY DEFAULT 'singleton',
                    is_complete   INTEGER NOT NULL DEFAULT 0,
                    completed_at  TEXT,
                    schema_ver    TEXT NOT NULL DEFAULT '1',
                    auth_mode     TEXT NOT NULL DEFAULT 'local',
                    db_provider   TEXT NOT NULL DEFAULT 'sqlite',
                    db_path       TEXT NOT NULL DEFAULT './beep-admin/admin.db',
                    jwt_secret    TEXT,
                    oidc_authority TEXT,
                    oidc_client_id TEXT
                );
                """, ct).ConfigureAwait(false);

            using (var setupCmd = conn.CreateCommand())
            {
                setupCmd.Transaction = tx;
                setupCmd.CommandText = """
                    INSERT INTO admin_setup_state (id, db_provider, db_path)
                    VALUES ('singleton', @provider, @path)
                    ON CONFLICT(id) DO NOTHING
                    """;
                setupCmd.Parameters.AddWithValue("@provider", "sqlite");
                setupCmd.Parameters.AddWithValue("@path", _displayPath);
                await setupCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            await ExecAsync(conn, tx, """
                CREATE TABLE IF NOT EXISTS admin_users (
                    id                    TEXT PRIMARY KEY,
                    email                 TEXT NOT NULL UNIQUE COLLATE NOCASE,
                    display_name          TEXT NOT NULL,
                    password_hash         TEXT NOT NULL,
                    role                  TEXT NOT NULL DEFAULT 'viewer',
                    is_active             INTEGER NOT NULL DEFAULT 1,
                    created_at            TEXT NOT NULL,
                    last_login_at         TEXT,
                    failed_login_attempts INTEGER NOT NULL DEFAULT 0,
                    locked_until          TEXT
                );
                """, ct).ConfigureAwait(false);

            await ExecAsync(conn, tx, """
                CREATE TABLE IF NOT EXISTS admin_refresh_tokens (
                    id         TEXT PRIMARY KEY,
                    user_id    TEXT NOT NULL REFERENCES admin_users(id) ON DELETE CASCADE,
                    token_hash TEXT NOT NULL UNIQUE,
                    expires_at TEXT NOT NULL,
                    is_revoked INTEGER NOT NULL DEFAULT 0
                );
                CREATE INDEX IF NOT EXISTS ix_rt_user     ON admin_refresh_tokens(user_id);
                CREATE INDEX IF NOT EXISTS ix_rt_expires  ON admin_refresh_tokens(expires_at);
                """, ct).ConfigureAwait(false);

            await ExecAsync(conn, tx, """
                CREATE TABLE IF NOT EXISTS api_keys (
                    id          TEXT PRIMARY KEY,
                    name        TEXT NOT NULL,
                    key_prefix  TEXT NOT NULL,
                    key_hash    TEXT NOT NULL UNIQUE,
                    scopes      TEXT NOT NULL DEFAULT '[]',
                    created_by  TEXT,
                    created_at  TEXT NOT NULL,
                    expires_at  TEXT,
                    is_revoked  INTEGER NOT NULL DEFAULT 0
                );
                """, ct).ConfigureAwait(false);

            await ExecAsync(conn, tx, """
                CREATE TABLE IF NOT EXISTS audit_log (
                    id          TEXT PRIMARY KEY,
                    timestamp   TEXT NOT NULL,
                    principal   TEXT,
                    action      TEXT NOT NULL,
                    resource    TEXT,
                    result      TEXT,
                    details     TEXT,
                    tenant      TEXT,
                    ip_address  TEXT
                );
                CREATE INDEX IF NOT EXISTS ix_audit_ts    ON audit_log(timestamp DESC);
                CREATE INDEX IF NOT EXISTS ix_audit_user  ON audit_log(principal);
                """, ct).ConfigureAwait(false);

            await ExecAsync(conn, tx, """
                CREATE TABLE IF NOT EXISTS auth_config (
                    id                  TEXT PRIMARY KEY DEFAULT 'singleton',
                    config_json         TEXT NOT NULL DEFAULT '{}'
                );
                INSERT OR IGNORE INTO auth_config (id) VALUES ('singleton');
                """, ct).ConfigureAwait(false);

            await ExecAsync(conn, tx, """
                CREATE TABLE IF NOT EXISTS nodes (
                    node_id       TEXT PRIMARY KEY,
                    url           TEXT NOT NULL DEFAULT '',
                    role          TEXT NOT NULL DEFAULT 'Broker',
                    leader_url    TEXT,
                    label         TEXT NOT NULL DEFAULT '',
                    status        TEXT NOT NULL DEFAULT 'Unknown',
                    topic_count   INTEGER NOT NULL DEFAULT 0,
                    uptime_ticks  INTEGER NOT NULL DEFAULT 0,
                    version       TEXT NOT NULL DEFAULT '',
                    last_probed   TEXT NOT NULL DEFAULT '0001-01-01T00:00:00.0000000Z',
                    registered_at TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS ix_nodes_role ON nodes(role);
                """, ct).ConfigureAwait(false);

            await ExecAsync(conn, tx, """
                CREATE TABLE IF NOT EXISTS node_configs (
                    node_id              TEXT PRIMARY KEY,
                    role                 TEXT,
                    port                 INTEGER NOT NULL DEFAULT 0,
                    storage_provider     TEXT,
                    storage_data_dir     TEXT,
                    storage_conn_string  TEXT,
                    cluster_seeds        TEXT,
                    replication_factor   INTEGER NOT NULL DEFAULT 1,
                    extra_json           TEXT,
                    updated_at           TEXT NOT NULL
                );
                """, ct).ConfigureAwait(false);

            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            throw;
        }
    }

    // ── Setup state ─────────────────────────────────────────────────────────────

    public async Task<AdminSetupState> GetSetupStateAsync(CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM admin_setup_state WHERE id = 'singleton'";
        using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await r.ReadAsync(ct).ConfigureAwait(false))
            return new AdminSetupState();

        return new AdminSetupState
        {
            Id            = r.GetString(r.GetOrdinal("id")),
            IsComplete    = r.GetInt32(r.GetOrdinal("is_complete")) == 1,
            CompletedAt   = ParseDateOpt(r, "completed_at"),
            SchemaVersion = r.GetString(r.GetOrdinal("schema_ver")),
            AuthMode      = r.GetString(r.GetOrdinal("auth_mode")),
            DbProvider    = r.GetString(r.GetOrdinal("db_provider")),
            DbPath        = r.GetString(r.GetOrdinal("db_path")),
            JwtSecret     = r.IsDBNull(r.GetOrdinal("jwt_secret")) ? null : r.GetString(r.GetOrdinal("jwt_secret")),
            OidcAuthority = r.IsDBNull(r.GetOrdinal("oidc_authority")) ? null : r.GetString(r.GetOrdinal("oidc_authority")),
            OidcClientId  = r.IsDBNull(r.GetOrdinal("oidc_client_id")) ? null : r.GetString(r.GetOrdinal("oidc_client_id")),
        };
    }

    public async Task SaveSetupStateAsync(AdminSetupState s, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO admin_setup_state
                (id, is_complete, completed_at, schema_ver, auth_mode, db_provider, db_path, jwt_secret, oidc_authority, oidc_client_id)
            VALUES
                (@id, @complete, @completedAt, @ver, @authMode, @provider, @path, @jwt, @oidcAuth, @oidcClient)
            ON CONFLICT(id) DO UPDATE SET
                is_complete    = excluded.is_complete,
                completed_at   = excluded.completed_at,
                schema_ver     = excluded.schema_ver,
                auth_mode      = excluded.auth_mode,
                db_provider    = excluded.db_provider,
                db_path        = excluded.db_path,
                jwt_secret     = excluded.jwt_secret,
                oidc_authority = excluded.oidc_authority,
                oidc_client_id = excluded.oidc_client_id
            """;
        cmd.Parameters.AddWithValue("@id",         s.Id);
        cmd.Parameters.AddWithValue("@complete",   s.IsComplete ? 1 : 0);
        cmd.Parameters.AddWithValue("@completedAt", (object?)s.CompletedAt?.ToString("O") ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@ver",        s.SchemaVersion);
        cmd.Parameters.AddWithValue("@authMode",   s.AuthMode);
        cmd.Parameters.AddWithValue("@provider",   s.DbProvider);
        cmd.Parameters.AddWithValue("@path",       s.DbPath);
        cmd.Parameters.AddWithValue("@jwt",        (object?)s.JwtSecret ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@oidcAuth",   (object?)s.OidcAuthority ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@oidcClient", (object?)s.OidcClientId ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    // ── Admin users ─────────────────────────────────────────────────────────────

    public async Task<AdminUser?> GetUserByEmailAsync(string email, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM admin_users WHERE email = @email";
        cmd.Parameters.AddWithValue("@email", email.ToLowerInvariant());
        using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await r.ReadAsync(ct).ConfigureAwait(false) ? ReadUser(r) : null;
    }

    public async Task<AdminUser?> GetUserByIdAsync(string id, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM admin_users WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await r.ReadAsync(ct).ConfigureAwait(false) ? ReadUser(r) : null;
    }

    public async Task<IReadOnlyList<AdminUser>> ListUsersAsync(CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM admin_users ORDER BY created_at";
        using var r   = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var list = new List<AdminUser>();
        while (await r.ReadAsync(ct).ConfigureAwait(false)) list.Add(ReadUser(r));
        return list;
    }

    public async Task UpsertUserAsync(AdminUser u, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO admin_users
                (id, email, display_name, password_hash, role, is_active,
                 created_at, last_login_at, failed_login_attempts, locked_until)
            VALUES
                (@id, @email, @name, @hash, @role, @active,
                 @created, @lastLogin, @failedAttempts, @lockedUntil)
            ON CONFLICT(id) DO UPDATE SET
                email                 = excluded.email,
                display_name          = excluded.display_name,
                password_hash         = excluded.password_hash,
                role                  = excluded.role,
                is_active             = excluded.is_active,
                last_login_at         = excluded.last_login_at,
                failed_login_attempts = excluded.failed_login_attempts,
                locked_until          = excluded.locked_until
            """;
        cmd.Parameters.AddWithValue("@id",            u.Id);
        cmd.Parameters.AddWithValue("@email",          u.Email.ToLowerInvariant());
        cmd.Parameters.AddWithValue("@name",           u.DisplayName);
        cmd.Parameters.AddWithValue("@hash",           u.PasswordHash);
        cmd.Parameters.AddWithValue("@role",           u.Role);
        cmd.Parameters.AddWithValue("@active",         u.IsActive ? 1 : 0);
        cmd.Parameters.AddWithValue("@created",        u.CreatedAt.ToString("O"));
        cmd.Parameters.AddWithValue("@lastLogin",      (object?)u.LastLoginAt?.ToString("O") ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@failedAttempts", u.FailedLoginAttempts);
        cmd.Parameters.AddWithValue("@lockedUntil",    (object?)u.LockedUntil?.ToString("O") ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task DeleteUserAsync(string id, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM admin_users WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    // ── Refresh tokens ──────────────────────────────────────────────────────────

    public async Task<AdminRefreshToken?> GetRefreshTokenByHashAsync(string tokenHash, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM admin_refresh_tokens WHERE token_hash = @hash AND is_revoked = 0";
        cmd.Parameters.AddWithValue("@hash", tokenHash);
        using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await r.ReadAsync(ct).ConfigureAwait(false)) return null;
        return new AdminRefreshToken
        {
            Id        = r.GetString(r.GetOrdinal("id")),
            UserId    = r.GetString(r.GetOrdinal("user_id")),
            TokenHash = r.GetString(r.GetOrdinal("token_hash")),
            ExpiresAt = DateTime.Parse(r.GetString(r.GetOrdinal("expires_at"))),
            IsRevoked = r.GetInt32(r.GetOrdinal("is_revoked")) == 1,
        };
    }

    public async Task SaveRefreshTokenAsync(AdminRefreshToken t, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO admin_refresh_tokens (id, user_id, token_hash, expires_at, is_revoked)
            VALUES (@id, @uid, @hash, @exp, @revoked)
            ON CONFLICT(id) DO NOTHING
            """;
        cmd.Parameters.AddWithValue("@id",      t.Id);
        cmd.Parameters.AddWithValue("@uid",     t.UserId);
        cmd.Parameters.AddWithValue("@hash",    t.TokenHash);
        cmd.Parameters.AddWithValue("@exp",     t.ExpiresAt.ToString("O"));
        cmd.Parameters.AddWithValue("@revoked", t.IsRevoked ? 1 : 0);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task RevokeRefreshTokenAsync(string tokenHash, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "UPDATE admin_refresh_tokens SET is_revoked = 1 WHERE token_hash = @hash";
        cmd.Parameters.AddWithValue("@hash", tokenHash);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task RevokeUserRefreshTokensAsync(string userId, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "UPDATE admin_refresh_tokens SET is_revoked = 1 WHERE user_id = @uid";
        cmd.Parameters.AddWithValue("@uid", userId);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task PurgeExpiredRefreshTokensAsync(CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM admin_refresh_tokens WHERE expires_at < @now";
        cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    // ── API keys ────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ApiKeyDto>> ListApiKeysAsync(CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM api_keys ORDER BY created_at DESC";
        using var r   = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var list = new List<ApiKeyDto>();
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            var revoked   = r.GetInt32(r.GetOrdinal("is_revoked")) == 1;
            var expiresAt = ParseDateOpt(r, "expires_at");
            var expired   = expiresAt.HasValue && expiresAt.Value < DateTime.UtcNow;
            list.Add(new ApiKeyDto
            {
                KeyId       = r.GetString(r.GetOrdinal("id")),
                Description = r.GetString(r.GetOrdinal("name")),
                Status      = revoked ? "Revoked" : expired ? "Expired" : "Active",
                Scopes      = JsonSerializer.Deserialize<List<string>>(r.GetString(r.GetOrdinal("scopes"))) ?? [],
                CreatedAt   = DateTimeOffset.Parse(r.GetString(r.GetOrdinal("created_at"))),
                ExpiresAt   = expiresAt.HasValue ? new DateTimeOffset(expiresAt.Value) : null,
            });
        }
        return list;
    }

    public async Task<ApiKeyRecord?> ValidateApiKeyAsync(string keyHash, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, scopes, expires_at FROM api_keys
            WHERE key_hash = @hash AND is_revoked = 0
              AND (expires_at IS NULL OR expires_at > @now)
            """;
        cmd.Parameters.AddWithValue("@hash", keyHash);
        cmd.Parameters.AddWithValue("@now",  DateTime.UtcNow.ToString("O"));
        using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await r.ReadAsync(ct).ConfigureAwait(false)) return null;

        var scopes    = JsonSerializer.Deserialize<string[]>(r.GetString(r.GetOrdinal("scopes"))) ?? [];
        var expiresAt = ParseDateOpt(r, "expires_at");
        return new ApiKeyRecord
        {
            KeyId       = r.GetString(r.GetOrdinal("id")),
            Scopes      = scopes,
            TenantScope = "*",
            ExpiresAt   = expiresAt.HasValue ? new DateTimeOffset(expiresAt.Value) : null,
        };
    }

    public async Task UpsertApiKeyAsync(string id, string name, string keyPrefix, string keyHash,
        IReadOnlyList<string> scopes, string? createdBy, DateTime createdAt,
        DateTime? expiresAt, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO api_keys (id, name, key_prefix, key_hash, scopes, created_by, created_at, expires_at, is_revoked)
            VALUES (@id, @name, @prefix, @hash, @scopes, @createdBy, @createdAt, @expiresAt, 0)
            ON CONFLICT(id) DO NOTHING
            """;
        cmd.Parameters.AddWithValue("@id",        id);
        cmd.Parameters.AddWithValue("@name",      name);
        cmd.Parameters.AddWithValue("@prefix",    keyPrefix);
        cmd.Parameters.AddWithValue("@hash",      keyHash);
        cmd.Parameters.AddWithValue("@scopes",    JsonSerializer.Serialize(scopes));
        cmd.Parameters.AddWithValue("@createdBy", (object?)createdBy ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@createdAt", createdAt.ToString("O"));
        cmd.Parameters.AddWithValue("@expiresAt", (object?)expiresAt?.ToString("O") ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task RevokeApiKeyAsync(string id, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "UPDATE api_keys SET is_revoked = 1 WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    // ── Audit log ───────────────────────────────────────────────────────────────

    public async Task AppendAuditLogAsync(AuditLogEntryDto entry, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO audit_log (id, timestamp, principal, action, resource, result, details, tenant, ip_address)
            VALUES (@id, @ts, @principal, @action, @resource, @result, @details, @tenant, @ip)
            """;
        cmd.Parameters.AddWithValue("@id",        entry.EntryId);
        cmd.Parameters.AddWithValue("@ts",        entry.Timestamp.ToString("O"));
        cmd.Parameters.AddWithValue("@principal", (object?)entry.Principal ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@action",    entry.Action);
        cmd.Parameters.AddWithValue("@resource",  (object?)entry.Resource ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@result",    entry.Result);
        cmd.Parameters.AddWithValue("@details",   (object?)entry.Details ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@tenant",    (object?)entry.Tenant ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@ip",        (object?)entry.IpAddress ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<(IReadOnlyList<AuditLogEntryDto> Items, int TotalCount)> QueryAuditLogAsync(
        AuditLogFilter filter, int page, int pageSize, CancellationToken ct = default)
    {
        var (where, parms) = BuildAuditFilter(filter);
        var total  = await CountAuditLogAsync(filter, ct).ConfigureAwait(false);
        var offset = (page - 1) * pageSize;

        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = $"SELECT * FROM audit_log{where} ORDER BY timestamp DESC LIMIT @limit OFFSET @offset";
        foreach (var (k, v) in parms) cmd.Parameters.AddWithValue(k, v);
        cmd.Parameters.AddWithValue("@limit",  pageSize);
        cmd.Parameters.AddWithValue("@offset", offset);

        using var r   = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var list = new List<AuditLogEntryDto>();
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(new AuditLogEntryDto
            {
                EntryId   = r.GetString(r.GetOrdinal("id")),
                Timestamp = DateTimeOffset.Parse(r.GetString(r.GetOrdinal("timestamp"))),
                Principal = r.IsDBNull(r.GetOrdinal("principal")) ? "" : r.GetString(r.GetOrdinal("principal")),
                Action    = r.GetString(r.GetOrdinal("action")),
                Resource  = r.IsDBNull(r.GetOrdinal("resource")) ? "" : r.GetString(r.GetOrdinal("resource")),
                Result    = r.IsDBNull(r.GetOrdinal("result")) ? "" : r.GetString(r.GetOrdinal("result")),
                Details   = r.IsDBNull(r.GetOrdinal("details")) ? null : r.GetString(r.GetOrdinal("details")),
                Tenant    = r.IsDBNull(r.GetOrdinal("tenant")) ? null : r.GetString(r.GetOrdinal("tenant")),
                IpAddress = r.IsDBNull(r.GetOrdinal("ip_address")) ? null : r.GetString(r.GetOrdinal("ip_address")),
            });
        }
        return (list, total);
    }

    public async Task<int> CountAuditLogAsync(AuditLogFilter filter, CancellationToken ct = default)
    {
        var (where, parms) = BuildAuditFilter(filter);
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM audit_log{where}";
        foreach (var (k, v) in parms) cmd.Parameters.AddWithValue(k, v);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false));
    }

    public async Task<int> PruneAuditLogAsync(DateTime olderThan, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM audit_log WHERE timestamp < @cutoff";
        cmd.Parameters.AddWithValue("@cutoff", olderThan.ToString("O"));
        return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    // ── Auth config ─────────────────────────────────────────────────────────────

    public async Task<AuthConfigDto> GetAuthConfigAsync(CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "SELECT config_json FROM auth_config WHERE id = 'singleton'";
        var json = (await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false)) as string;
        if (string.IsNullOrWhiteSpace(json)) return new AuthConfigDto();
        return JsonSerializer.Deserialize<AuthConfigDto>(json) ?? new AuthConfigDto();
    }

    public async Task SaveAuthConfigAsync(AuthConfigDto config, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO auth_config (id, config_json) VALUES ('singleton', @json)
            ON CONFLICT(id) DO UPDATE SET config_json = excluded.config_json
            """;
        cmd.Parameters.AddWithValue("@json", JsonSerializer.Serialize(config));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    // ── Node registry ───────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<TheTechIdea.Beep.StreamandEvents.RemoteNodeInfo>> ListNodesAsync(
        CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM nodes ORDER BY registered_at";
        using var r   = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var list = new List<TheTechIdea.Beep.StreamandEvents.RemoteNodeInfo>();
        while (await r.ReadAsync(ct).ConfigureAwait(false)) list.Add(ReadNode(r));
        return list;
    }

    public async Task<TheTechIdea.Beep.StreamandEvents.RemoteNodeInfo?> GetNodeByIdAsync(
        string nodeId, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM nodes WHERE node_id = @id";
        cmd.Parameters.AddWithValue("@id", nodeId);
        using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await r.ReadAsync(ct).ConfigureAwait(false) ? ReadNode(r) : null;
    }

    public async Task UpsertNodeAsync(TheTechIdea.Beep.StreamandEvents.RemoteNodeInfo node,
        CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO nodes
                (node_id, url, role, leader_url, label, status, topic_count, uptime_ticks,
                 version, last_probed, registered_at)
            VALUES
                (@id, @url, @role, @leader, @label, @status, @topics, @uptime,
                 @ver, @lastProbed, @regAt)
            ON CONFLICT(node_id) DO UPDATE SET
                url           = excluded.url,
                role          = excluded.role,
                leader_url    = excluded.leader_url,
                label         = excluded.label,
                status        = excluded.status,
                topic_count   = excluded.topic_count,
                uptime_ticks  = excluded.uptime_ticks,
                version       = excluded.version,
                last_probed   = excluded.last_probed
            """;
        cmd.Parameters.AddWithValue("@id",        node.NodeId);
        cmd.Parameters.AddWithValue("@url",       node.Url);
        cmd.Parameters.AddWithValue("@role",      node.Role);
        cmd.Parameters.AddWithValue("@leader",    (object?)node.LeaderUrl ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@label",     node.Label);
        cmd.Parameters.AddWithValue("@status",    node.Status);
        cmd.Parameters.AddWithValue("@topics",    node.TopicCount);
        cmd.Parameters.AddWithValue("@uptime",    node.Uptime.Ticks);
        cmd.Parameters.AddWithValue("@ver",       node.Version);
        cmd.Parameters.AddWithValue("@lastProbed", node.LastProbed.ToString("O"));
        cmd.Parameters.AddWithValue("@regAt",     node.RegisteredAt.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<bool> DeleteNodeAsync(string nodeId, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM nodes WHERE node_id = @id";
        cmd.Parameters.AddWithValue("@id", nodeId);
        var affected = await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        return affected > 0;
    }

    // ── Node configurations ─────────────────────────────────────────────────────

    public async Task<TheTechIdea.Beep.StreamandEvents.NodeConfigRecord?> GetNodeConfigAsync(
        string nodeId, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM node_configs WHERE node_id = @id";
        cmd.Parameters.AddWithValue("@id", nodeId);
        using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await r.ReadAsync(ct).ConfigureAwait(false) ? ReadNodeConfig(r) : null;
    }

    public async Task SaveNodeConfigAsync(string nodeId,
        TheTechIdea.Beep.StreamandEvents.NodeConfigRecord cfg,
        CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO node_configs
                (node_id, role, port, storage_provider, storage_data_dir,
                 storage_conn_string, cluster_seeds, replication_factor, extra_json, updated_at)
            VALUES
                (@id, @role, @port, @provider, @dataDir,
                 @connStr, @seeds, @rf, @extra, @now)
            ON CONFLICT(node_id) DO UPDATE SET
                role                = excluded.role,
                port                = excluded.port,
                storage_provider    = excluded.storage_provider,
                storage_data_dir    = excluded.storage_data_dir,
                storage_conn_string = excluded.storage_conn_string,
                cluster_seeds       = excluded.cluster_seeds,
                replication_factor  = excluded.replication_factor,
                extra_json          = excluded.extra_json,
                updated_at          = excluded.updated_at
            """;
        cmd.Parameters.AddWithValue("@id",       nodeId);
        cmd.Parameters.AddWithValue("@role",     (object?)cfg.Role ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@port",     cfg.Port);
        cmd.Parameters.AddWithValue("@provider", (object?)cfg.StorageProvider ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@dataDir",  (object?)cfg.StorageDataDir ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@connStr",  (object?)cfg.StorageConnectionString ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@seeds",    (object?)cfg.ClusterSeeds ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@rf",       cfg.ReplicationFactor);
        cmd.Parameters.AddWithValue("@extra",    cfg.Extra is not null
                                                     ? JsonSerializer.Serialize(cfg.Extra)
                                                     : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("@now",      DateTime.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<bool> DeleteNodeConfigAsync(string nodeId, CancellationToken ct = default)
    {
        using var conn = await OpenAsync(ct).ConfigureAwait(false);
        using var cmd  = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM node_configs WHERE node_id = @id";
        cmd.Parameters.AddWithValue("@id", nodeId);
        var affected = await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        return affected > 0;
    }

    // ── Private helpers ─────────────────────────────────────────────────────────

    private async Task<SqliteConnection> OpenAsync(CancellationToken ct)
    {
        var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);
        // Enable WAL mode on every connection for better concurrency
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;";
        await pragma.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        return conn;
    }

    private static async Task ExecAsync(SqliteConnection conn, SqliteTransaction tx, string sql, CancellationToken ct)
    {
        foreach (var statement in sql.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (string.IsNullOrWhiteSpace(statement)) continue;
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = statement;
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
    }

    private static AdminUser ReadUser(SqliteDataReader r) => new()
    {
        Id                  = r.GetString(r.GetOrdinal("id")),
        Email               = r.GetString(r.GetOrdinal("email")),
        DisplayName         = r.GetString(r.GetOrdinal("display_name")),
        PasswordHash        = r.GetString(r.GetOrdinal("password_hash")),
        Role                = r.GetString(r.GetOrdinal("role")),
        IsActive            = r.GetInt32(r.GetOrdinal("is_active")) == 1,
        CreatedAt           = DateTime.Parse(r.GetString(r.GetOrdinal("created_at"))),
        LastLoginAt         = ParseDateOpt(r, "last_login_at"),
        FailedLoginAttempts = r.GetInt32(r.GetOrdinal("failed_login_attempts")),
        LockedUntil         = ParseDateOpt(r, "locked_until"),
    };

    private static TheTechIdea.Beep.StreamandEvents.RemoteNodeInfo ReadNode(SqliteDataReader r)
    {
        var uptimeTicks = r.GetInt64(r.GetOrdinal("uptime_ticks"));
        return new TheTechIdea.Beep.StreamandEvents.RemoteNodeInfo
        {
            NodeId       = r.GetString(r.GetOrdinal("node_id")),
            Url          = r.GetString(r.GetOrdinal("url")),
            Role         = r.GetString(r.GetOrdinal("role")),
            LeaderUrl    = r.IsDBNull(r.GetOrdinal("leader_url")) ? null : r.GetString(r.GetOrdinal("leader_url")),
            Label        = r.GetString(r.GetOrdinal("label")),
            Status       = r.GetString(r.GetOrdinal("status")),
            TopicCount   = r.GetInt32(r.GetOrdinal("topic_count")),
            Uptime       = TimeSpan.FromTicks(uptimeTicks),
            Version      = r.GetString(r.GetOrdinal("version")),
            LastProbed   = DateTime.Parse(r.GetString(r.GetOrdinal("last_probed"))),
            RegisteredAt = DateTime.Parse(r.GetString(r.GetOrdinal("registered_at"))),
        };
    }

    private static TheTechIdea.Beep.StreamandEvents.NodeConfigRecord ReadNodeConfig(SqliteDataReader r)
    {
        var extraOrd = r.GetOrdinal("extra_json");
        Dictionary<string, string>? extra = null;
        if (!r.IsDBNull(extraOrd))
        {
            var extraJson = r.GetString(extraOrd);
            extra = JsonSerializer.Deserialize<Dictionary<string, string>>(extraJson);
        }

        return new TheTechIdea.Beep.StreamandEvents.NodeConfigRecord
        {
            NodeId                  = r.GetString(r.GetOrdinal("node_id")),
            Role                    = r.IsDBNull(r.GetOrdinal("role"))                 ? null : r.GetString(r.GetOrdinal("role")),
            Port                    = r.GetInt32(r.GetOrdinal("port")),
            StorageProvider         = r.IsDBNull(r.GetOrdinal("storage_provider"))     ? null : r.GetString(r.GetOrdinal("storage_provider")),
            StorageDataDir          = r.IsDBNull(r.GetOrdinal("storage_data_dir"))     ? null : r.GetString(r.GetOrdinal("storage_data_dir")),
            StorageConnectionString = r.IsDBNull(r.GetOrdinal("storage_conn_string"))  ? null : r.GetString(r.GetOrdinal("storage_conn_string")),
            ClusterSeeds            = r.IsDBNull(r.GetOrdinal("cluster_seeds"))        ? null : r.GetString(r.GetOrdinal("cluster_seeds")),
            ReplicationFactor       = r.GetInt32(r.GetOrdinal("replication_factor")),
            Extra                   = extra,
        };
    }

    private static DateTime? ParseDateOpt(SqliteDataReader r, string col)
    {
        var ord = r.GetOrdinal(col);
        return r.IsDBNull(ord) ? null : DateTime.Parse(r.GetString(ord));
    }

    private static (string Where, List<(string Key, object Value)> Parms) BuildAuditFilter(AuditLogFilter f)
    {
        var clauses = new List<string>();
        var parms   = new List<(string, object)>();

        if (!string.IsNullOrWhiteSpace(f.Principal))
        {
            clauses.Add("principal LIKE @principal");
            parms.Add(("@principal", $"%{f.Principal}%"));
        }
        if (!string.IsNullOrWhiteSpace(f.Action))
        {
            clauses.Add("action LIKE @action");
            parms.Add(("@action", $"%{f.Action}%"));
        }
        if (!string.IsNullOrWhiteSpace(f.Resource))
        {
            clauses.Add("resource LIKE @resource");
            parms.Add(("@resource", $"%{f.Resource}%"));
        }
        if (!string.IsNullOrWhiteSpace(f.Result))
        {
            clauses.Add("result = @result");
            parms.Add(("@result", f.Result));
        }
        if (f.From.HasValue)
        {
            clauses.Add("timestamp >= @from");
            parms.Add(("@from", f.From.Value.ToString("O")));
        }
        if (f.To.HasValue)
        {
            clauses.Add("timestamp <= @to");
            parms.Add(("@to", f.To.Value.ToString("O")));
        }

        var where = clauses.Count > 0 ? " WHERE " + string.Join(" AND ", clauses) : "";
        return (where, parms);
    }
}
