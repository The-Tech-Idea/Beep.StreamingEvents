using Beep.StreamingEvents.Web.ApiService.Administration.Db;
using Beep.StreamingEvents.Web.ApiService.Administration.Models;
using Beep.StreamingEvents.Web.ApiService.Administration.Stores;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Administration;

public sealed class PersistenceBackendParityRegressionTest
{
    [Fact]
    public async Task AdminDbContexts_RoundTripEquivalentSecurityState_AcrossJsonAndSqlite()
    {
        var jsonSnapshot = await ExerciseAdminDbContextAsync("json");
        var sqliteSnapshot = await ExerciseAdminDbContextAsync("sqlite");

        Assert.Equal(jsonSnapshot, sqliteSnapshot);
    }

    [Fact]
    public async Task NodePersistenceBackends_RoundTripEquivalentNodeConfigState_AcrossJsonAndSqlite()
    {
        var jsonSnapshot = await ExerciseNodeRepositoryAsync("json");
        var sqliteSnapshot = await ExerciseNodeRepositoryAsync("sqlite");

        Assert.Equal(jsonSnapshot, sqliteSnapshot);
    }

    private static async Task<AdminStateSnapshot> ExerciseAdminDbContextAsync(string provider)
    {
        var (context, options, tempDirectory) = CreateAdminDbContext(provider);
        try
        {
            await context.EnsureCreatedAsync();

            await context.SaveSetupStateAsync(new AdminSetupState
            {
                Id = "singleton",
                IsComplete = true,
                CompletedAt = new DateTime(2026, 4, 8, 9, 0, 0, DateTimeKind.Utc),
                AuthMode = AdminAuthModes.Local,
                DbProvider = provider,
                DbPath = options.GetDefaultPath(provider),
                JwtSecret = "shared-secret",
            });

            var user = new AdminUser
            {
                Id = "admin-parity",
                Email = "parity@example.com",
                DisplayName = "Parity Admin",
                PasswordHash = "hash-value",
                Role = AdminRoles.Admin,
                IsActive = true,
                CreatedAt = new DateTime(2026, 4, 8, 9, 5, 0, DateTimeKind.Utc),
            };
            await context.UpsertUserAsync(user);

            var refreshToken = new AdminRefreshToken
            {
                Id = "rt-parity",
                UserId = user.Id,
                TokenHash = "refresh-parity",
                ExpiresAt = new DateTime(2026, 4, 8, 11, 0, 0, DateTimeKind.Utc),
                IsRevoked = false,
            };
            await context.SaveRefreshTokenAsync(refreshToken);

            await context.UpsertApiKeyAsync(
                id: "key-parity",
                name: "Parity key",
                keyPrefix: "parity",
                keyHash: "api-parity",
                scopes: ["admin.read", "admin.write"],
                createdBy: user.Id,
                createdAt: new DateTime(2026, 4, 8, 9, 10, 0, DateTimeKind.Utc),
                expiresAt: new DateTime(2026, 4, 12, 0, 0, 0, DateTimeKind.Utc));

            await context.SaveAuthConfigAsync(new AuthConfigDto
            {
                Mode = AuthMode.Jwt,
                Audience = "beep-admin",
                TokenExpiryMinutes = 45,
            });

            await context.AppendAuditLogAsync(new AuditLogEntryDto
            {
                EntryId = "audit-parity",
                Timestamp = new DateTimeOffset(2026, 4, 8, 9, 20, 0, TimeSpan.Zero),
                Principal = user.Email,
                Action = "login",
                Resource = "admin/auth",
                Result = "Success",
            });

            var state = await context.GetSetupStateAsync();
            var storedUser = await context.GetUserByEmailAsync("PARITY@EXAMPLE.COM");
            var storedToken = await context.GetRefreshTokenByHashAsync("refresh-parity");
            var apiKey = await context.ValidateApiKeyAsync("api-parity");
            var authConfig = await context.GetAuthConfigAsync();
            var audit = await context.QueryAuditLogAsync(new AuditLogFilter { Action = "log" }, 1, 10);

            return new AdminStateSnapshot(
                state.IsComplete,
                state.AuthMode,
                storedUser!.Id,
                storedUser.Email,
                storedToken!.Id,
                apiKey!.KeyId,
                string.Join(",", apiKey.Scopes),
                authConfig.Mode,
                audit.Items.Count);
        }
        finally
        {
            Cleanup(tempDirectory);
        }
    }

    private static async Task<NodePersistenceSnapshot> ExerciseNodeRepositoryAsync(string provider)
    {
        var tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "beep-streamingevents-web-tests",
            Guid.NewGuid().ToString("N"));

        INodeRepository repository;
        IDisposable? disposable = null;

        if (string.Equals(provider, "json", StringComparison.OrdinalIgnoreCase))
        {
            var options = Options.Create(new NodeRepositoryOptions
            {
                ConfigDirectory = Path.Combine(tempDirectory, "node-configs"),
                RegistryFilePath = Path.Combine(tempDirectory, "beep-nodes.json"),
            });
            var jsonRepository = new JsonFileNodeRepository(options);
            repository = jsonRepository;
            disposable = jsonRepository;
        }
        else
        {
            var options = new AdminPersistenceOptions
            {
                Provider = "sqlite",
                SqlitePath = Path.Combine(tempDirectory, "admin.db"),
                JsonPath = Path.Combine(tempDirectory, "admin.json"),
                AuditLogRetentionDays = 14,
            };
            var db = new SqliteAdminDbContext(Options.Create(options), NullLogger<SqliteAdminDbContext>.Instance);
            await db.EnsureCreatedAsync();

            var sqliteRepository = new SqliteNodeRepository(db, NullLogger<SqliteNodeRepository>.Instance);
            repository = sqliteRepository;
        }

        try
        {
            await repository.EnsureInitializedAsync();

            var registeredAt = new DateTime(2026, 4, 8, 10, 0, 0, DateTimeKind.Utc);
            await repository.UpsertNodeAsync(new RemoteNodeInfo
            {
                NodeId = "node-parity",
                Url = "http://localhost:9097",
                Role = "ControllerBroker",
                Label = "Parity Node",
                Status = "configured",
                RegisteredAt = registeredAt,
            });

            await repository.SaveNodeConfigAsync("node-parity", new NodeConfigRecord
            {
                Role = "ControllerBroker",
                Port = 9097,
                StorageProvider = "file",
                StorageDataDir = "./data/parity-node",
                ClusterSeeds = "http://localhost:9097",
                ReplicationFactor = 2,
                Extra = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["checkpoint.provider"] = "redis",
                    ["node.display.name"] = "Parity Node",
                },
            });

            var node = await repository.GetNodeAsync("node-parity");
            var config = await repository.GetNodeConfigAsync("node-parity");
            var canonical = BeepStreamConfigFile.FromNodeConfigRecord(config!);
            var removedConfig = await repository.RemoveNodeConfigAsync("node-parity");
            var removedNode = await repository.RemoveNodeAsync("node-parity");

            return new NodePersistenceSnapshot(
                node!.NodeId,
                node.Url,
                node.Role,
                node.Label,
                node.RegisteredAt,
                config!.StorageProvider!,
                canonical.GetString("storage.file.data.dir")!,
                config.ClusterSeeds!,
                config.ReplicationFactor,
                canonical.GetString("checkpoint.provider")!,
                canonical.GetString("node.display.name")!,
                removedConfig,
                removedNode);
        }
        finally
        {
            disposable?.Dispose();
            Cleanup(tempDirectory);
        }
    }

    private static (IAdminDbContext Context, AdminPersistenceOptions Options, string TempDirectory) CreateAdminDbContext(string provider)
    {
        var tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "beep-streamingevents-web-tests",
            Guid.NewGuid().ToString("N"));
        var options = new AdminPersistenceOptions
        {
            Provider = provider,
            SqlitePath = Path.Combine(tempDirectory, "admin.db"),
            JsonPath = Path.Combine(tempDirectory, "admin.json"),
            AuditLogRetentionDays = 14,
        };

        IAdminDbContext context = string.Equals(provider, "json", StringComparison.OrdinalIgnoreCase)
            ? new JsonAdminDbContext(Options.Create(options), NullLogger<JsonAdminDbContext>.Instance)
            : new SqliteAdminDbContext(Options.Create(options), NullLogger<SqliteAdminDbContext>.Instance);

        return (context, options, tempDirectory);
    }

    private static void Cleanup(string tempDirectory)
    {
        if (Directory.Exists(tempDirectory))
            Directory.Delete(tempDirectory, recursive: true);
    }

    private sealed record AdminStateSnapshot(
        bool SetupComplete,
        string SetupAuthMode,
        string UserId,
        string UserEmail,
        string RefreshTokenId,
        string ApiKeyId,
        string ApiScopes,
        string AuthConfigMode,
        int AuditCount);

    private sealed record NodePersistenceSnapshot(
        string NodeId,
        string Url,
        string Role,
        string Label,
        DateTime RegisteredAt,
        string StorageProvider,
        string StorageDataDir,
        string ClusterSeeds,
        int ReplicationFactor,
        string CheckpointProvider,
        string DisplayName,
        bool RemovedConfig,
        bool RemovedNode);
}