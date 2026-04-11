using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Services;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class StorageBackupReliabilityRegressionTest
{
    [Fact]
    public async Task BackupAsync_OffsetWildcardUnsupported_LogsWarning_AndCompletesArchive()
    {
        await using var sourceInner = new InMemoryStorageProvider();
        await using var source = new OffsetListingFaultStorageProvider(sourceInner);
        await sourceInner.InitializeAsync();

        const string topic = "backup-offsets";
        await sourceInner.CreateTopicAsync(topic, 1, TopicStorageConfig.Default);
        await sourceInner.AppendAsync(topic, 0, new StoredMessage
        {
            Key = "k1",
            Value = Encoding.UTF8.GetBytes("payload"),
            Timestamp = DateTime.UtcNow,
            EventId = Guid.NewGuid().ToString("N")
        });

        var archivePath = Path.Combine(Path.GetTempPath(), $"backup-{Guid.NewGuid():N}.ndjson.gz");
        var logger = new TestLogger<StorageBackupService>();
        var service = new StorageBackupService(logger);

        try
        {
            var stats = await service.BackupAsync(source, archivePath);

            Assert.Equal(1, stats.TopicCount);
            Assert.Equal(1, stats.MessageCount);
            Assert.Equal(0, stats.OffsetCount);
            Assert.True(File.Exists(archivePath));
            Assert.True(new FileInfo(archivePath).Length > 0);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning
                && entry.Message.Contains("skipped consumer offset export", StringComparison.OrdinalIgnoreCase)
                && entry.Message.Contains(source.ProviderName, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            if (File.Exists(archivePath))
                File.Delete(archivePath);
        }
    }
}