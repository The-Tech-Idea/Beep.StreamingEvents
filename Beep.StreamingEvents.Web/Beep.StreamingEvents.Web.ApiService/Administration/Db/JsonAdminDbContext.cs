using System.Text.Json;
using Beep.StreamingEvents.Web.ApiService.Administration.Models;
using Microsoft.Extensions.Options;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.ApiService.Administration.Db;

/// <summary>
/// Flat-file JSON implementation of <see cref="IAdminDbContext"/>.
/// Stores the admin state in a single document and persists updates atomically.
/// </summary>
public sealed class JsonAdminDbContext : IAdminDbContext
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    private readonly AdminPersistenceOptions _options;
    private readonly string _filePath;
    private readonly ILogger<JsonAdminDbContext> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private JsonAdminDocument? _document;

    public JsonAdminDbContext(
        IOptions<AdminPersistenceOptions> options,
        ILogger<JsonAdminDbContext> logger)
    {
        _options = options.Value ?? new AdminPersistenceOptions();
        _filePath = _options.ResolvePath("json");
        _logger = logger;

        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        _logger.LogInformation("JSON admin DB: {Path}", _filePath);
    }

    public Task EnsureCreatedAsync(CancellationToken ct = default)
        => WriteLockedAsync(static _ => { }, ct, persistChanges: false, ensureFileExists: true);

    public Task<AdminSetupState> GetSetupStateAsync(CancellationToken ct = default)
        => ReadLockedAsync(doc => Clone(doc.SetupState), ct);

    public Task SaveSetupStateAsync(AdminSetupState state, CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            var next = Clone(state);
            next.DbProvider = AdminPersistenceOptions.NormalizeProvider(next.DbProvider);
            if (string.IsNullOrWhiteSpace(next.DbPath))
            {
                next.DbPath = _options.GetDefaultPath(next.DbProvider);
            }

            doc.SetupState = next;
        }, ct);

    public Task<AdminUser?> GetUserByEmailAsync(string email, CancellationToken ct = default)
        => ReadLockedAsync(doc =>
        {
            var normalizedEmail = email.Trim();
            var user = doc.Users.FirstOrDefault(candidate =>
                string.Equals(candidate.Email, normalizedEmail, StringComparison.OrdinalIgnoreCase));
            return user is null ? null : Clone(user);
        }, ct);

    public Task<AdminUser?> GetUserByIdAsync(string id, CancellationToken ct = default)
        => ReadLockedAsync(doc =>
        {
            var user = doc.Users.FirstOrDefault(candidate => string.Equals(candidate.Id, id, StringComparison.Ordinal));
            return user is null ? null : Clone(user);
        }, ct);

    public Task<IReadOnlyList<AdminUser>> ListUsersAsync(CancellationToken ct = default)
        => ReadLockedAsync<IReadOnlyList<AdminUser>>(doc =>
            doc.Users
                .OrderBy(user => user.CreatedAt)
                .Select(Clone)
                .ToList(), ct);

    public Task UpsertUserAsync(AdminUser user, CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            var next = Clone(user);
            next.Email = next.Email.Trim().ToLowerInvariant();

            var index = doc.Users.FindIndex(candidate =>
                string.Equals(candidate.Id, next.Id, StringComparison.Ordinal));
            if (index < 0)
            {
                index = doc.Users.FindIndex(candidate =>
                    string.Equals(candidate.Email, next.Email, StringComparison.OrdinalIgnoreCase));
            }

            if (index >= 0)
            {
                doc.Users[index] = next;
            }
            else
            {
                doc.Users.Add(next);
            }
        }, ct);

    public Task DeleteUserAsync(string id, CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            doc.Users.RemoveAll(user => string.Equals(user.Id, id, StringComparison.Ordinal));
            doc.RefreshTokens.RemoveAll(token => string.Equals(token.UserId, id, StringComparison.Ordinal));
        }, ct);

    public Task<AdminRefreshToken?> GetRefreshTokenByHashAsync(string tokenHash, CancellationToken ct = default)
        => ReadLockedAsync(doc =>
        {
            var token = doc.RefreshTokens.FirstOrDefault(candidate =>
                string.Equals(candidate.TokenHash, tokenHash, StringComparison.Ordinal) && !candidate.IsRevoked);
            return token is null ? null : Clone(token);
        }, ct);

    public Task SaveRefreshTokenAsync(AdminRefreshToken token, CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            var exists = doc.RefreshTokens.Any(candidate =>
                string.Equals(candidate.Id, token.Id, StringComparison.Ordinal)
                || string.Equals(candidate.TokenHash, token.TokenHash, StringComparison.Ordinal));
            if (!exists)
            {
                doc.RefreshTokens.Add(Clone(token));
            }
        }, ct);

    public Task RevokeRefreshTokenAsync(string tokenHash, CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            foreach (var token in doc.RefreshTokens.Where(candidate =>
                         string.Equals(candidate.TokenHash, tokenHash, StringComparison.Ordinal)))
            {
                token.IsRevoked = true;
            }
        }, ct);

    public Task RevokeUserRefreshTokensAsync(string userId, CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            foreach (var token in doc.RefreshTokens.Where(candidate =>
                         string.Equals(candidate.UserId, userId, StringComparison.Ordinal)))
            {
                token.IsRevoked = true;
            }
        }, ct);

    public Task PurgeExpiredRefreshTokensAsync(CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            var now = DateTime.UtcNow;
            doc.RefreshTokens.RemoveAll(token => token.ExpiresAt < now);
        }, ct);

    public Task<IReadOnlyList<ApiKeyDto>> ListApiKeysAsync(CancellationToken ct = default)
        => ReadLockedAsync<IReadOnlyList<ApiKeyDto>>(doc =>
            doc.ApiKeys
                .OrderByDescending(entry => entry.CreatedAt)
                .Select(entry => new ApiKeyDto
                {
                    KeyId = entry.Id,
                    Description = entry.Name,
                    Status = entry.IsRevoked
                        ? "Revoked"
                        : entry.ExpiresAt.HasValue && entry.ExpiresAt.Value < DateTime.UtcNow
                            ? "Expired"
                            : "Active",
                    Scopes = entry.Scopes.ToList(),
                    TenantScope = entry.TenantScope,
                    CreatedAt = new DateTimeOffset(entry.CreatedAt),
                    ExpiresAt = entry.ExpiresAt.HasValue ? new DateTimeOffset(entry.ExpiresAt.Value) : null,
                })
                .ToList(), ct);

    public Task<ApiKeyRecord?> ValidateApiKeyAsync(string keyHash, CancellationToken ct = default)
        => ReadLockedAsync(doc =>
        {
            var now = DateTime.UtcNow;
            var entry = doc.ApiKeys.FirstOrDefault(candidate =>
                string.Equals(candidate.KeyHash, keyHash, StringComparison.Ordinal)
                && !candidate.IsRevoked
                && (!candidate.ExpiresAt.HasValue || candidate.ExpiresAt.Value > now));

            return entry is null
                ? null
                : new ApiKeyRecord
                {
                    KeyId = entry.Id,
                    Scopes = entry.Scopes.ToArray(),
                    TenantScope = entry.TenantScope,
                    ExpiresAt = entry.ExpiresAt.HasValue ? new DateTimeOffset(entry.ExpiresAt.Value) : null,
                };
        }, ct);

    public Task UpsertApiKeyAsync(
        string id,
        string name,
        string keyPrefix,
        string keyHash,
        IReadOnlyList<string> scopes,
        string? createdBy,
        DateTime createdAt,
        DateTime? expiresAt,
        CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            var exists = doc.ApiKeys.Any(entry =>
                string.Equals(entry.Id, id, StringComparison.Ordinal)
                || string.Equals(entry.KeyHash, keyHash, StringComparison.Ordinal));
            if (exists)
            {
                return;
            }

            doc.ApiKeys.Add(new JsonApiKeyEntry
            {
                Id = id,
                Name = name,
                KeyPrefix = keyPrefix,
                KeyHash = keyHash,
                Scopes = scopes.ToList(),
                CreatedBy = createdBy,
                CreatedAt = createdAt,
                ExpiresAt = expiresAt,
                TenantScope = "*",
            });
        }, ct);

    public Task RevokeApiKeyAsync(string id, CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            var entry = doc.ApiKeys.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, id, StringComparison.Ordinal));
            if (entry is not null)
            {
                entry.IsRevoked = true;
            }
        }, ct);

    public Task AppendAuditLogAsync(AuditLogEntryDto entry, CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            doc.AuditLog.RemoveAll(candidate => string.Equals(candidate.EntryId, entry.EntryId, StringComparison.Ordinal));
            doc.AuditLog.Add(Clone(entry));
        }, ct);

    public Task<(IReadOnlyList<AuditLogEntryDto> Items, int TotalCount)> QueryAuditLogAsync(
        AuditLogFilter filter,
        int page,
        int pageSize,
        CancellationToken ct = default)
        => ReadLockedAsync(doc =>
        {
            var filtered = ApplyAuditFilter(doc.AuditLog, filter).ToList();
            var total = filtered.Count;
            var items = filtered
                .OrderByDescending(entry => entry.Timestamp)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(Clone)
                .ToList();
            return ((IReadOnlyList<AuditLogEntryDto>)items, total);
        }, ct);

    public Task<int> CountAuditLogAsync(AuditLogFilter filter, CancellationToken ct = default)
        => ReadLockedAsync(doc => ApplyAuditFilter(doc.AuditLog, filter).Count(), ct);

    public Task<int> PruneAuditLogAsync(DateTime olderThan, CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            var removed = doc.AuditLog.RemoveAll(entry => entry.Timestamp.UtcDateTime < olderThan);
            return removed;
        }, ct);

    public Task<AuthConfigDto> GetAuthConfigAsync(CancellationToken ct = default)
        => ReadLockedAsync(doc => Clone(doc.AuthConfig), ct);

    public Task SaveAuthConfigAsync(AuthConfigDto config, CancellationToken ct = default)
        => WriteLockedAsync(doc => doc.AuthConfig = Clone(config), ct);

    public Task<IReadOnlyList<RemoteNodeInfo>> ListNodesAsync(CancellationToken ct = default)
        => ReadLockedAsync<IReadOnlyList<RemoteNodeInfo>>(doc =>
            doc.Nodes
                .OrderBy(node => node.RegisteredAt)
                .Select(Clone)
                .ToList(), ct);

    public Task<RemoteNodeInfo?> GetNodeByIdAsync(string nodeId, CancellationToken ct = default)
        => ReadLockedAsync(doc =>
        {
            var node = doc.Nodes.FirstOrDefault(candidate =>
                string.Equals(candidate.NodeId, nodeId, StringComparison.Ordinal));
            return node is null ? null : Clone(node);
        }, ct);

    public Task UpsertNodeAsync(RemoteNodeInfo node, CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            var next = Clone(node);
            var index = doc.Nodes.FindIndex(candidate =>
                string.Equals(candidate.NodeId, next.NodeId, StringComparison.Ordinal));
            if (index >= 0)
            {
                next.RegisteredAt = doc.Nodes[index].RegisteredAt;
                doc.Nodes[index] = next;
            }
            else
            {
                doc.Nodes.Add(next);
            }
        }, ct);

    public Task<bool> DeleteNodeAsync(string nodeId, CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            return doc.Nodes.RemoveAll(candidate =>
                       string.Equals(candidate.NodeId, nodeId, StringComparison.Ordinal)) > 0;
        }, ct);

    public Task<NodeConfigRecord?> GetNodeConfigAsync(string nodeId, CancellationToken ct = default)
        => ReadLockedAsync(doc =>
        {
            var config = doc.NodeConfigs.FirstOrDefault(candidate =>
                string.Equals(candidate.NodeId, nodeId, StringComparison.Ordinal));
            return config is null ? null : Clone(config);
        }, ct);

    public Task SaveNodeConfigAsync(string nodeId, NodeConfigRecord config, CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            var next = Clone(config);
            next.NodeId = nodeId;

            var index = doc.NodeConfigs.FindIndex(candidate =>
                string.Equals(candidate.NodeId, nodeId, StringComparison.Ordinal));
            if (index >= 0)
            {
                doc.NodeConfigs[index] = next;
            }
            else
            {
                doc.NodeConfigs.Add(next);
            }
        }, ct);

    public Task<bool> DeleteNodeConfigAsync(string nodeId, CancellationToken ct = default)
        => WriteLockedAsync(doc =>
        {
            return doc.NodeConfigs.RemoveAll(candidate =>
                       string.Equals(candidate.NodeId, nodeId, StringComparison.Ordinal)) > 0;
        }, ct);

    private async Task<T> ReadLockedAsync<T>(Func<JsonAdminDocument, T> action, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await EnsureLoadedUnsafeAsync(ct).ConfigureAwait(false);
            return action(_document!);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task WriteLockedAsync(
        Action<JsonAdminDocument> action,
        CancellationToken ct,
        bool persistChanges = true,
        bool ensureFileExists = false)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await EnsureLoadedUnsafeAsync(ct).ConfigureAwait(false);
            action(_document!);
            if (persistChanges || ensureFileExists)
            {
                await SaveDocumentUnsafeAsync(ct).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<T> WriteLockedAsync<T>(Func<JsonAdminDocument, T> action, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await EnsureLoadedUnsafeAsync(ct).ConfigureAwait(false);
            var result = action(_document!);
            await SaveDocumentUnsafeAsync(ct).ConfigureAwait(false);
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task EnsureLoadedUnsafeAsync(CancellationToken ct)
    {
        if (_document is not null)
        {
            return;
        }

        if (!File.Exists(_filePath))
        {
            _document = CreateDefaultDocument();
            await SaveDocumentUnsafeAsync(ct).ConfigureAwait(false);
            return;
        }

        await using var stream = File.OpenRead(_filePath);
        _document = await JsonSerializer.DeserializeAsync<JsonAdminDocument>(stream, JsonOptions, ct).ConfigureAwait(false)
            ?? CreateDefaultDocument();
        NormalizeDocument(_document);
    }

    private async Task SaveDocumentUnsafeAsync(CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);

        var tempPath = _filePath + ".tmp";
        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, _document, JsonOptions, ct).ConfigureAwait(false);
            await stream.FlushAsync(ct).ConfigureAwait(false);
        }

        File.Move(tempPath, _filePath, overwrite: true);
    }

    private JsonAdminDocument CreateDefaultDocument()
        => new()
        {
            SetupState = new AdminSetupState
            {
                DbProvider = "json",
                DbPath = _options.GetDefaultPath("json"),
            },
            AuthConfig = new AuthConfigDto(),
        };

    private void NormalizeDocument(JsonAdminDocument document)
    {
        document.SetupState ??= new AdminSetupState();
        document.SetupState.DbProvider = AdminPersistenceOptions.NormalizeProvider(document.SetupState.DbProvider);
        if (string.IsNullOrWhiteSpace(document.SetupState.DbPath))
        {
            document.SetupState.DbPath = _options.GetDefaultPath(document.SetupState.DbProvider);
        }

        document.Users ??= [];
        document.RefreshTokens ??= [];
        document.ApiKeys ??= [];
        document.AuditLog ??= [];
        document.AuthConfig ??= new AuthConfigDto();
        document.Nodes ??= [];
        document.NodeConfigs ??= [];
    }

    private static IEnumerable<AuditLogEntryDto> ApplyAuditFilter(
        IEnumerable<AuditLogEntryDto> entries,
        AuditLogFilter filter)
    {
        var query = entries;
        if (!string.IsNullOrWhiteSpace(filter.Principal))
        {
            query = query.Where(entry => entry.Principal.Contains(filter.Principal, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(filter.Action))
        {
            query = query.Where(entry => entry.Action.Contains(filter.Action, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(filter.Resource))
        {
            query = query.Where(entry => entry.Resource.Contains(filter.Resource, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(filter.Result))
        {
            query = query.Where(entry => string.Equals(entry.Result, filter.Result, StringComparison.OrdinalIgnoreCase));
        }

        if (filter.From.HasValue)
        {
            query = query.Where(entry => entry.Timestamp >= filter.From.Value);
        }

        if (filter.To.HasValue)
        {
            query = query.Where(entry => entry.Timestamp <= filter.To.Value);
        }

        return query;
    }

    private static T Clone<T>(T value)
        => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, JsonOptions), JsonOptions)!;

    private sealed class JsonAdminDocument
    {
        public AdminSetupState SetupState { get; set; } = new();
        public List<AdminUser> Users { get; set; } = [];
        public List<AdminRefreshToken> RefreshTokens { get; set; } = [];
        public List<JsonApiKeyEntry> ApiKeys { get; set; } = [];
        public List<AuditLogEntryDto> AuditLog { get; set; } = [];
        public AuthConfigDto AuthConfig { get; set; } = new();
        public List<RemoteNodeInfo> Nodes { get; set; } = [];
        public List<NodeConfigRecord> NodeConfigs { get; set; } = [];
    }

    private sealed class JsonApiKeyEntry
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string KeyPrefix { get; set; } = string.Empty;
        public string KeyHash { get; set; } = string.Empty;
        public List<string> Scopes { get; set; } = [];
        public string? CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? ExpiresAt { get; set; }
        public bool IsRevoked { get; set; }
        public string TenantScope { get; set; } = "*";
    }
}