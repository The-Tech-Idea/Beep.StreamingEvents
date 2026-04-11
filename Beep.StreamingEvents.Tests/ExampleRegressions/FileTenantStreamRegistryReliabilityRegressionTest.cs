using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileTenantStreamRegistryReliabilityRegressionTest
{
    [Fact]
    public async Task RegisterAsync_CorruptExistingTenantDocument_IsLogged_AndOverwritten()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileTenantStreamRegistry>();
            var registry = new FileTenantStreamRegistry(root, logger: logger);

            await registry.RegisterAsync(CreateContext("tenant-a", "Tenant A"));
            await OverwriteTenantFileAsync(root, "tenant-a", "{not-json");

            await registry.RegisterAsync(CreateContext("tenant-a", "Tenant A Recovered"));
            var recovered = await registry.GetAsync("tenant-a");

            Assert.NotNull(recovered);
            Assert.Equal("Tenant A Recovered", recovered!.TenantName);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("register", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt tenant document", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task GetAsync_CorruptTenantDocument_IsLogged_AndReturnsNull()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileTenantStreamRegistry>();
            var registry = new FileTenantStreamRegistry(root, logger: logger);

            await registry.RegisterAsync(CreateContext("tenant-b", "Tenant B"));
            await OverwriteTenantFileAsync(
                root,
                "tenant-b",
                """
                {
                  "TenantId": "tenant-b",
                  "TenantName": "Tenant B",
                  "IsActive": true,
                  "CreatedAt": "not-a-date"
                }
                """);

            var tenant = await registry.GetAsync("tenant-b");
            var isActive = await registry.IsTenantActiveAsync("tenant-b");

            Assert.Null(tenant);
            Assert.False(isActive);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("get tenant", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt tenant document", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ListActiveAsync_CorruptTenantDocument_IsLogged_AndValidTenantsStillReturn()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileTenantStreamRegistry>();
            var registry = new FileTenantStreamRegistry(root, logger: logger);

            await registry.RegisterAsync(CreateContext("tenant-c", "Tenant C"));
            await registry.RegisterAsync(CreateContext("tenant-d", "Tenant D"));
            await OverwriteTenantFileAsync(root, "tenant-d", "{not-json");

            var active = await registry.ListActiveAsync();

            Assert.Contains(active, tenant => tenant.TenantId == "tenant-c");
            Assert.DoesNotContain(active, tenant => tenant.TenantId == "tenant-d");
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("list active", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt tenant document", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task StreamLifecycleEventsAsync_CorruptEventDocument_IsLogged_AndValidLaterEventsStillReturn()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileTenantStreamRegistry>();
            var registry = new FileTenantStreamRegistry(root, logger: logger);

            await registry.RegisterAsync(CreateContext("tenant-e", "Tenant E"));
            await registry.RegisterAsync(CreateContext("tenant-f", "Tenant F"));
            await OverwriteFirstEventFileAsync(root, "{not-json");

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await using var enumerator = registry.StreamLifecycleEventsAsync(cts.Token).GetAsyncEnumerator(cts.Token);

            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal("tenant-f", enumerator.Current.TenantId);
            Assert.Equal(TenantStreamEvent.Types.Registered, enumerator.Current.EventType);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("stream lifecycle events", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt tenant lifecycle event", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static TenantStreamContext CreateContext(string tenantId, string tenantName)
    {
        return new TenantStreamContext
        {
            TenantId = tenantId,
            TenantName = tenantName,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            Quota = TenantQuotaPolicy.Default
        };
    }

    private static async Task OverwriteTenantFileAsync(string root, string tenantId, string content)
    {
        var path = Path.Combine(root, "__tenants", tenantId + ".json");
        await File.WriteAllTextAsync(path, content);
    }

    private static async Task OverwriteFirstEventFileAsync(string root, string content)
    {
        var path = Directory.GetFiles(Path.Combine(root, "__tenants", "__events"), "*.json")
            .OrderBy(Path.GetFileName)
            .First();
        await File.WriteAllTextAsync(path, content);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-file-tenant-registry-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}