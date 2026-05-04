using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using TheTechIdea.Beep.StreamandEvents.Infrastructure.Audit;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Administration;

public sealed class InMemoryAuditLogStoreRegressionTest
{
    [Fact]
    public async Task QueryAsync_FiltersByPrincipalActionResourceAndResult()
    {
        var store = new InMemoryAuditLogStore();

        await store.AppendAsync(new AuditLogEntryDto
        {
            EntryId = "audit-1",
            Timestamp = new DateTimeOffset(2026, 4, 11, 13, 0, 0, TimeSpan.Zero),
            Principal = "admin@example.com",
            Action = "restart-node",
            Resource = "cluster/node-1",
            Result = "Ok",
        });

        await store.AppendAsync(new AuditLogEntryDto
        {
            EntryId = "audit-2",
            Timestamp = new DateTimeOffset(2026, 4, 11, 13, 1, 0, TimeSpan.Zero),
            Principal = "admin@example.com",
            Action = "restart-node",
            Resource = "cluster/node-2",
            Result = "Ok",
        });

        await store.AppendAsync(new AuditLogEntryDto
        {
            EntryId = "audit-3",
            Timestamp = new DateTimeOffset(2026, 4, 11, 13, 2, 0, TimeSpan.Zero),
            Principal = "support@example.com",
            Action = "restart-node",
            Resource = "cluster/node-1",
            Result = "Error",
        });

        var (items, totalCount) = await store.QueryAsync(
            new AuditLogFilter
            {
                Principal = "admin@",
                Action = "restart",
                Resource = "node-1",
                Result = "Ok",
            },
            1,
            10);

        var entry = Assert.Single(items);
        Assert.Equal(1, totalCount);
        Assert.Equal("audit-1", entry.EntryId);
        Assert.Equal("cluster/node-1", entry.Resource);
        Assert.Equal("Ok", entry.Result);
    }
}