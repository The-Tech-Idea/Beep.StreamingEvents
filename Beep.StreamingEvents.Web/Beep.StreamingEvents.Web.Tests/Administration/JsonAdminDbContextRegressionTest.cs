using Beep.StreamingEvents.Web.ApiService.Administration.Db;
using Beep.StreamingEvents.Web.ApiService.Administration.Models;
using Beep.StreamingEvents.Web.ApiService.Administration.Services;
using Beep.StreamingEvents.Web.ApiService.Administration.Stores;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Administration;

public sealed class JsonAdminDbContextRegressionTest
{
    [Fact]
    public void AdminPersistenceOptions_DerivesJsonPathFromSqlitePath()
    {
        var options = new AdminPersistenceOptions
        {
            Provider = "json",
            SqlitePath = Path.Combine("beep-admin", "custom-admin.db"),
        };

        Assert.Equal("json", options.GetNormalizedProvider());
        Assert.Equal(
            Path.GetFullPath(Path.Combine("beep-admin", "custom-admin.json")),
            options.ResolvePath("json"));
    }

    [Fact]
    public async Task AdminSetupService_ApplyStep1_UsesProviderSpecificDefaultPath()
    {
        var (db, options, tempDirectory) = CreateContext();
        try
        {
            await db.EnsureCreatedAsync();

            var service = new AdminSetupService(
                new AdminSetupStore(db),
                db,
                Options.Create(options),
                new AdminPasswordHasher(new PasswordHasher<AdminUser>()),
                NullLogger<AdminSetupService>.Instance);

            var errors = await service.ApplyStep1Async(new WizardStep1Dto("json", null));
            var summary = await service.GetSummaryAsync();

            Assert.Empty(errors);
            Assert.Equal("json", summary.DbProvider);
            Assert.Equal(options.GetDefaultPath("json"), summary.DbPath);
        }
        finally
        {
            Cleanup(tempDirectory);
        }
    }

    [Fact]
    public async Task JsonAdminDbContext_RoundTripsSecurityState()
    {
        var (db, options, tempDirectory) = CreateContext();
        try
        {
            await db.EnsureCreatedAsync();

            await db.SaveSetupStateAsync(new AdminSetupState
            {
                Id = "singleton",
                IsComplete = true,
                CompletedAt = new DateTime(2026, 4, 7, 12, 30, 0, DateTimeKind.Utc),
                AuthMode = AdminAuthModes.Local,
                DbProvider = "json",
                DbPath = options.GetDefaultPath("json"),
                JwtSecret = "local-secret",
            });

            var user = new AdminUser
            {
                Id = "admin-1",
                Email = "admin@example.com",
                DisplayName = "Admin User",
                PasswordHash = "hash",
                Role = AdminRoles.Admin,
                IsActive = true,
                CreatedAt = new DateTime(2026, 4, 7, 12, 0, 0, DateTimeKind.Utc),
            };
            await db.UpsertUserAsync(user);

            var refreshToken = new AdminRefreshToken
            {
                Id = "rt-1",
                UserId = user.Id,
                TokenHash = "refresh-hash",
                ExpiresAt = DateTime.UtcNow.AddHours(2),
                IsRevoked = false,
            };
            await db.SaveRefreshTokenAsync(refreshToken);

            await db.UpsertApiKeyAsync(
                id: "key-1",
                name: "Primary key",
                keyPrefix: "primary",
                keyHash: "api-hash",
                scopes: ["admin.read", "admin.write"],
                createdBy: user.Id,
                createdAt: new DateTime(2026, 4, 7, 13, 0, 0, DateTimeKind.Utc),
                expiresAt: DateTime.UtcNow.AddDays(3));

            await db.SaveAuthConfigAsync(new AuthConfigDto
            {
                Mode = AuthMode.Jwt,
                Audience = "beep-admin",
                TokenExpiryMinutes = 45,
            });

            await db.AppendAuditLogAsync(new AuditLogEntryDto
            {
                EntryId = "audit-1",
                Timestamp = new DateTimeOffset(2026, 4, 7, 13, 15, 0, TimeSpan.Zero),
                Principal = user.Email,
                Action = "login",
                Resource = "admin/auth",
                Result = "Success",
            });

            var state = await db.GetSetupStateAsync();
            var storedUser = await db.GetUserByEmailAsync("ADMIN@EXAMPLE.COM");
            var storedToken = await db.GetRefreshTokenByHashAsync("refresh-hash");
            var apiRecord = await db.ValidateApiKeyAsync("api-hash");
            var authConfig = await db.GetAuthConfigAsync();
            var audit = await db.QueryAuditLogAsync(new AuditLogFilter { Action = "log" }, 1, 10);

            Assert.True(state.IsComplete);
            Assert.Equal("json", state.DbProvider);
            Assert.NotNull(storedUser);
            Assert.Equal(user.Id, storedUser!.Id);
            Assert.NotNull(storedToken);
            Assert.Equal(refreshToken.Id, storedToken!.Id);
            Assert.NotNull(apiRecord);
            Assert.Equal("key-1", apiRecord!.KeyId);
            Assert.Equal(AuthMode.Jwt, authConfig.Mode);
            Assert.Single(audit.Items);

            await db.RevokeRefreshTokenAsync("refresh-hash");
            await db.RevokeApiKeyAsync("key-1");

            Assert.Null(await db.GetRefreshTokenByHashAsync("refresh-hash"));
            Assert.Null(await db.ValidateApiKeyAsync("api-hash"));
        }
        finally
        {
            Cleanup(tempDirectory);
        }
    }

    [Fact]
    public async Task JsonAdminDbContext_RoundTripsNodeState()
    {
        var (db, _, tempDirectory) = CreateContext();
        try
        {
            await db.EnsureCreatedAsync();

            var registeredAt = new DateTime(2026, 4, 7, 14, 0, 0, DateTimeKind.Utc);
            await db.UpsertNodeAsync(new RemoteNodeInfo
            {
                NodeId = "node-a",
                Url = "http://localhost:9091",
                Role = "ControllerBroker",
                Label = "Primary Node",
                Status = "Running",
                TopicCount = 4,
                Uptime = TimeSpan.FromMinutes(15),
                Version = "1.2.3",
                LastProbed = new DateTime(2026, 4, 7, 14, 5, 0, DateTimeKind.Utc),
                RegisteredAt = registeredAt,
            });

            await db.SaveNodeConfigAsync("node-a", new NodeConfigRecord
            {
                Role = "ControllerBroker",
                Port = 9091,
                StorageProvider = "file",
                StorageDataDir = "./data/node-a",
                ClusterSeeds = "http://localhost:9091",
                ReplicationFactor = 2,
                Extra = new Dictionary<string, string>
                {
                    ["node.label"] = "Primary Node",
                },
            });

            var nodes = await db.ListNodesAsync();
            var node = await db.GetNodeByIdAsync("node-a");
            var config = await db.GetNodeConfigAsync("node-a");

            Assert.Single(nodes);
            Assert.NotNull(node);
            Assert.Equal(registeredAt, node!.RegisteredAt);
            Assert.NotNull(config);
            Assert.Equal("file", config!.StorageProvider);
            Assert.Equal("./data/node-a", config.StorageDataDir);

            await db.DeleteNodeConfigAsync("node-a");
            await db.DeleteNodeAsync("node-a");

            Assert.Null(await db.GetNodeConfigAsync("node-a"));
            Assert.Empty(await db.ListNodesAsync());
        }
        finally
        {
            Cleanup(tempDirectory);
        }
    }

    [Fact]
    public async Task JsonAdminDbContext_QueryAuditLog_FiltersByResource()
    {
        var (db, _, tempDirectory) = CreateContext();
        try
        {
            await db.EnsureCreatedAsync();

            await db.AppendAuditLogAsync(new AuditLogEntryDto
            {
                EntryId = "audit-node-1",
                Timestamp = new DateTimeOffset(2026, 4, 11, 13, 0, 0, TimeSpan.Zero),
                Principal = "admin@example.com",
                Action = "restart-node",
                Resource = "node-1",
                Result = "Ok",
            });

            await db.AppendAuditLogAsync(new AuditLogEntryDto
            {
                EntryId = "audit-node-2",
                Timestamp = new DateTimeOffset(2026, 4, 11, 13, 1, 0, TimeSpan.Zero),
                Principal = "admin@example.com",
                Action = "restart-node",
                Resource = "node-2",
                Result = "Ok",
            });

            var audit = await db.QueryAuditLogAsync(new AuditLogFilter { Resource = "node-1" }, 1, 10);

            var entry = Assert.Single(audit.Items);
            Assert.Equal("node-1", entry.Resource);
        }
        finally
        {
            Cleanup(tempDirectory);
        }
    }

    private static (JsonAdminDbContext Context, AdminPersistenceOptions Options, string TempDirectory) CreateContext()
    {
        var tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "beep-streamingevents-web-tests",
            Guid.NewGuid().ToString("N"));
        var options = new AdminPersistenceOptions
        {
            Provider = "json",
            SqlitePath = Path.Combine(tempDirectory, "admin.db"),
            JsonPath = Path.Combine(tempDirectory, "admin.json"),
            AuditLogRetentionDays = 14,
        };

        return (
            new JsonAdminDbContext(Options.Create(options), NullLogger<JsonAdminDbContext>.Instance),
            options,
            tempDirectory);
    }

    private static void Cleanup(string tempDirectory)
    {
        if (Directory.Exists(tempDirectory))
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }
}