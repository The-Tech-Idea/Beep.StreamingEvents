using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileBasedStorageProviderReliabilityRegressionTest
{
    [Fact]
    public async Task ReadAsync_CorruptPersistedHeaders_IsLogged_AndMessageStillReturns()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            CorruptRecordHeaders(root, "orders", 0, 0);

            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            var message = Assert.Single(messages);
            Assert.Equal("order-1", message.Key);
            Assert.Equal("created", message.EventType);
            Assert.True(message.Headers == null || message.Headers.Count == 0);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("invalid headers", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task AppendAsync_SegmentLogPathIsDirectory_IsRemoved_AndAppendSucceeds()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            ReplaceSegmentPathWithDirectory(root, "orders", 0, 0, ".log");

            var offset = await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(0, offset);
            Assert.Equal(0, latestOffset);
            var message = Assert.Single(messages);
            Assert.Equal("order-1", message.Key);
            Assert.True(File.Exists(Path.Combine(root, "orders", "partition-0", "segment-0.log")));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("append removed blocking segment log directory", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task AppendAsync_SegmentIndexPathIsDirectory_IsRemoved_AndAppendSucceeds()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            ReplaceSegmentPathWithDirectory(root, "orders", 0, 0, ".idx");

            var offset = await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(0, offset);
            Assert.Equal(0, latestOffset);
            var message = Assert.Single(messages);
            Assert.Equal("order-1", message.Key);
            Assert.True(File.Exists(Path.Combine(root, "orders", "partition-0", "segment-0.idx")));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("append removed blocking segment index directory", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task AppendAsync_RollFailureAfterWrite_IsLogged_AndWrittenMessageStillPersists()
    {
        var root = CreateTempDirectory();
        FileStream? lockedIndex = null;
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, maxSegmentBytes: 1, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            var lockedIndexPath = Path.Combine(root, "orders", "partition-0", "segment-1.idx");
            lockedIndex = new FileStream(lockedIndexPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

            var offset = await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(0, offset);
            Assert.Equal(0, latestOffset);
            var message = Assert.Single(messages);
            Assert.Equal("order-1", message.Key);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("preserved written record", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("failed to roll segment", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            lockedIndex?.Dispose();
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task AppendAsync_RollTargetIndexPathIsDirectory_IsRemoved_AndNextSegmentOpens()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, maxSegmentBytes: 1, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            ReplaceSegmentPathWithDirectory(root, "orders", 0, 1, ".idx");

            var firstOffset = await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            var secondOffset = await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(0, firstOffset);
            Assert.Equal(1, secondOffset);
            Assert.Equal(1, latestOffset);
            Assert.Equal(2, messages.Count);
            Assert.True(File.Exists(Path.Combine(root, "orders", "partition-0", "segment-1.idx")));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("append removed blocking segment index directory", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task AppendAsync_IndexWriteFailureAfterWrite_IsLogged_AndWrittenMessageStillPersists()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, indexIntervalBytes: 1, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            DisposeActiveIndexStream(storage, "orders", 0);

            var offset = await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(1, offset);
            Assert.Equal(1, latestOffset);
            Assert.Equal(2, messages.Count);
            Assert.Equal("order-2", messages[1].Key);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("failed to write sparse index entry", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("preserved written record", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task AppendAsync_ActiveLogFlushFailure_IsLogged_AndNextAppendRecoversWithNewSegment()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            ReplaceActiveLogWithThrowOnFlush(storage, "orders", 0);

            await Assert.ThrowsAnyAsync<Exception>(() => storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2")));

            var latestAfterFailure = await storage.GetLatestOffsetAsync("orders", 0);
            var messagesAfterFailure = await storage.ReadAsync("orders", 0, 0, 10);
            Assert.Equal(1, latestAfterFailure);
            Assert.Contains(messagesAfterFailure, message => message.Key == "order-1");

            var thirdOffset = await storage.AppendAsync("orders", 0, CreateStoredMessage("order-3", "shipped", "evt-3"));
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(2, thirdOffset);
            Assert.Equal(2, latestOffset);
            Assert.Contains(messages, message => message.Key == "order-1");
            Assert.Contains(messages, message => message.Key == "order-3");
            Assert.True(File.Exists(Path.Combine(root, "orders", "partition-0", "segment-2.log")));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("failed to flush active segment log", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("abandoning active segment", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ApplyRetentionAsync_CompactionCloseFailure_IsLogged_AndExistingMessagesRemainReadable()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.CreateTopicAsync("orders", 1, new TopicStorageConfig { IsCompacted = true });
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            ReplaceActiveLogWithThrowOnFlush(storage, "orders", 0);

            await Assert.ThrowsAnyAsync<Exception>(() => storage.ApplyRetentionAsync("orders"));
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(1, latestOffset);
            Assert.Equal(2, messages.Count);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("failed to close active segment", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("compaction rewrite", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task DisposeAsync_ActiveLogFlushFailure_IsLogged_AndShutdownStillCompletes()
    {
        var root = CreateTempDirectory();
        var deleted = false;
        var disposed = false;
        var logger = new TestLogger<FileBasedStorageProvider>();
        var storage = new FileBasedStorageProvider(root, logger: logger);

        try
        {
            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.CreateTopicAsync("audit", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("audit", 0, CreateStoredMessage("audit-1", "logged", "evt-2"));
            ReplaceActiveLogWithThrowOnFlush(storage, "orders", 0);

            await storage.DisposeAsync();
            disposed = true;
            Directory.Delete(root, recursive: true);
            deleted = true;

            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("failed to close active segment", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("shutdown", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            if (!disposed)
            {
                await storage.DisposeAsync();
            }

            if (!deleted && Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public async Task InitializeAsync_LastSegmentIndexPathIsDirectory_IsLogged_Cleaned_AndRecoveryContinuesWithNewSegment()
    {
        var root = CreateTempDirectory();
        try
        {
            await using (var seed = new FileBasedStorageProvider(root))
            {
                await seed.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
                await seed.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            }

            var unreadableIndexPath = Path.Combine(root, "orders", "partition-0", "segment-0.idx");
            ReplaceIndexFileWithDirectory(root, "orders", 0, 0);

            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.InitializeAsync();

            var latestAfterRecover = await storage.GetLatestOffsetAsync("orders", 0);
            var messagesAfterRecover = await storage.ReadAsync("orders", 0, 0, 10);
            var nextOffset = await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(0, latestAfterRecover);
            Assert.Single(messagesAfterRecover);
            Assert.Equal("order-1", messagesAfterRecover[0].Key);
            Assert.Equal(1, nextOffset);
            Assert.Equal(1, latestOffset);
            Assert.Equal(2, messages.Count);
            Assert.Equal("order-2", messages[1].Key);
            Assert.False(Directory.Exists(unreadableIndexPath));
            Assert.True(File.Exists(Path.Combine(root, "orders", "partition-0", "segment-1.log")));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("failed to reopen last segment", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("opening a new segment", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("recovery reopen cleanup removed blocking segment index directory", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("corrupt sparse index", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InitializeAsync_FallbackSegmentLogPathIsDirectory_IsRemoved_AndRecoveryContinuesWithNewSegment()
    {
        var root = CreateTempDirectory();
        try
        {
            await using (var seed = new FileBasedStorageProvider(root))
            {
                await seed.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
                await seed.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            }

            ReplaceIndexFileWithDirectory(root, "orders", 0, 0);
            ReplaceSegmentPathWithDirectory(root, "orders", 0, 1, ".log");

            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.InitializeAsync();

            var latestAfterRecover = await storage.GetLatestOffsetAsync("orders", 0);
            var messagesAfterRecover = await storage.ReadAsync("orders", 0, 0, 10);
            var nextOffset = await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(0, latestAfterRecover);
            Assert.Single(messagesAfterRecover);
            Assert.Equal("order-1", messagesAfterRecover[0].Key);
            Assert.Equal(1, nextOffset);
            Assert.Equal(1, latestOffset);
            Assert.Equal(2, messages.Count);
            Assert.Equal("order-2", messages[1].Key);
            Assert.True(File.Exists(Path.Combine(root, "orders", "partition-0", "segment-1.log")));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("failed to reopen last segment", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("recovery tail cleanup removed blocking segment log directory", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InitializeAsync_UnreadableLastSegmentLog_IsLogged_Cleaned_AndLaterStartupDoesNotRediscoverIt()
    {
        var root = CreateTempDirectory();
        try
        {
            await using (var seed = new FileBasedStorageProvider(root))
            {
                await seed.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
                await seed.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            }

            var unreadableLogPath = Path.Combine(root, "orders", "partition-0", "segment-1.log");
            var unreadableIndexPath = Path.Combine(root, "orders", "partition-0", "segment-1.idx");
            Directory.CreateDirectory(unreadableLogPath);
            Directory.CreateDirectory(unreadableIndexPath);

            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.InitializeAsync();

            var latestAfterRecover = await storage.GetLatestOffsetAsync("orders", 0);
            var messagesAfterRecover = await storage.ReadAsync("orders", 0, 0, 10);
            var nextOffset = await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(0, latestAfterRecover);
            Assert.Single(messagesAfterRecover);
            Assert.Equal("order-1", messagesAfterRecover[0].Key);
            Assert.Equal(1, nextOffset);
            Assert.Equal(1, latestOffset);
            Assert.Equal(2, messages.Count);
            Assert.Equal("order-2", messages[1].Key);
            Assert.False(Directory.Exists(unreadableLogPath));
            Assert.False(Directory.Exists(unreadableIndexPath));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("skipped unreadable last segment", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("recovery tail cleanup removed blocking segment log directory", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("recovery tail cleanup removed blocking segment index directory", StringComparison.OrdinalIgnoreCase));

            var laterLogger = new TestLogger<FileBasedStorageProvider>();
            await using var laterStorage = new FileBasedStorageProvider(root, logger: laterLogger);

            await laterStorage.InitializeAsync();

            var laterLatestOffset = await laterStorage.GetLatestOffsetAsync("orders", 0);
            var laterMessages = await laterStorage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(1, laterLatestOffset);
            Assert.Equal(2, laterMessages.Count);
            Assert.DoesNotContain(laterLogger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("skipped unreadable last segment", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_UnreadableEarlierSegmentLog_IsLogged_AndLaterReadableMessagesStillReturn()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, maxSegmentBytes: 1, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            ReplaceSegmentPathWithDirectory(root, "orders", 0, 0, ".log");

            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            var message = Assert.Single(messages);
            Assert.Equal(1, message.Offset);
            Assert.Equal("order-2", message.Key);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("skipped unreadable segment log", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_UnreadableEarlierSegmentIndexDirectory_IsLogged_Cleaned_AndLaterReadDoesNotRepeatWarning()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, maxSegmentBytes: 1, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));

            var unreadableIndexPath = Path.Combine(root, "orders", "partition-0", "segment-0.idx");
            ReplaceIndexFileWithDirectory(root, "orders", 0, 0);

            var firstRead = await storage.ReadAsync("orders", 0, 0, 10);
            var corruptWarningsAfterFirstRead = logger.Entries.Count(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("ignored corrupt sparse index", StringComparison.OrdinalIgnoreCase));

            var secondRead = await storage.ReadAsync("orders", 0, 0, 10);
            var corruptWarningsAfterSecondRead = logger.Entries.Count(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("ignored corrupt sparse index", StringComparison.OrdinalIgnoreCase));

            Assert.Equal(2, firstRead.Count);
            Assert.Equal(2, secondRead.Count);
            Assert.False(Directory.Exists(unreadableIndexPath));
            Assert.Equal(1, corruptWarningsAfterFirstRead);
            Assert.Equal(corruptWarningsAfterFirstRead, corruptWarningsAfterSecondRead);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("read sparse index cleanup removed blocking segment index directory", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ListSegmentsAsync_UnreadableEarlierSegmentLog_IsLogged_AndLaterReadableSegmentStillReturns()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, maxSegmentBytes: 1, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            ReplaceSegmentPathWithDirectory(root, "orders", 0, 0, ".log");

            var segments = await storage.ListSegmentsAsync("orders", 0);

            var segment = Assert.Single(segments);
            Assert.Equal("segment-1", segment.SegmentId);
            Assert.Equal(1, segment.StartOffset);
            Assert.Equal(1, segment.EndOffset);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("skipped unreadable segment log", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ApplyRetentionAsync_CountBasedRetention_UnreadableClosedSegmentLog_IsLogged_AndReadableLatestSegmentRemains()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, maxSegmentBytes: 1, logger: logger);

            await storage.CreateTopicAsync("orders", 1, new TopicStorageConfig { MaxMessageCount = 1 });
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-3", "shipped", "evt-3"));
            ReplaceSegmentPathWithDirectory(root, "orders", 0, 0, ".log");

            await storage.ApplyRetentionAsync("orders");

            var earliestOffset = await storage.GetEarliestOffsetAsync("orders", 0);
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(2, earliestOffset);
            Assert.Equal(2, latestOffset);
            var message = Assert.Single(messages);
            Assert.Equal("order-3", message.Key);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("count messages skipped unreadable segment log", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ApplyRetentionAsync_Compaction_UnreadableClosedSegmentLog_IsLogged_AndReadableMessagesAreRewritten()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, maxSegmentBytes: 1, logger: logger);

            await storage.CreateTopicAsync("orders", 1, new TopicStorageConfig { IsCompacted = true });
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-3", "shipped", "evt-3"));
            ReplaceSegmentPathWithDirectory(root, "orders", 0, 1, ".log");

            await storage.ApplyRetentionAsync("orders");

            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(1, latestOffset);
            Assert.Collection(messages,
                first =>
                {
                    Assert.Equal(0, first.Offset);
                    Assert.Equal("order-1", first.Key);
                },
                second =>
                {
                    Assert.Equal(1, second.Offset);
                    Assert.Equal("order-3", second.Key);
                });
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("compaction rewrite skipped unreadable segment log", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("compaction removed blocking segment log directory", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ApplyRetentionAsync_Compaction_UnreadableInitialRewriteTarget_IsRemoved_AndReadableMessagesAreRewritten()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, maxSegmentBytes: 1, logger: logger);

            await storage.CreateTopicAsync("orders", 1, new TopicStorageConfig { IsCompacted = true });
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order", "shipped", "evt-2"));
            ReplaceSegmentPathWithDirectory(root, "orders", 0, 0, ".log");

            await storage.ApplyRetentionAsync("orders");

            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(0, latestOffset);
            var message = Assert.Single(messages);
            Assert.Equal(0, message.Offset);
            Assert.Equal("order", message.Key);
            Assert.Equal("shipped", message.EventType);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("compaction removed blocking segment log directory", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_CorruptPersistedRecord_IsLogged_AndLaterValidRecordStillReturns()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            CorruptRecordTimestamp(root, "orders", 0, 0);

            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            var message = Assert.Single(messages);
            Assert.Equal(1, message.Offset);
            Assert.Equal("order-2", message.Key);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("skipped corrupt record", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_InvalidPersistedValueLength_IsLogged_AndLaterValidRecordStillReturns()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            CorruptRecordValueLength(root, "orders", 0, 0);

            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            var message = Assert.Single(messages);
            Assert.Equal(1, message.Offset);
            Assert.Equal("order-2", message.Key);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("skipped corrupt record", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_TruncatedSparseIndexEntry_IsLogged_Cleaned_AndMessagesStillReturn()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, maxSegmentBytes: 1, indexIntervalBytes: 1, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            TruncateSparseIndexTail(root, "orders", 0, 4);
            var indexPath = GetIndexPath(root, "orders", 0);

            var firstRead = await storage.ReadAsync("orders", 0, 0, 10);
            var warningsAfterFirstRead = logger.Entries.Count(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("truncated index entry", StringComparison.OrdinalIgnoreCase));
            var secondRead = await storage.ReadAsync("orders", 0, 0, 10);
            var warningsAfterSecondRead = logger.Entries.Count(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("truncated index entry", StringComparison.OrdinalIgnoreCase));

            Assert.Equal(2, firstRead.Count);
            Assert.Equal(2, secondRead.Count);
            Assert.Equal("order-1", firstRead[0].Key);
            Assert.Equal("order-2", firstRead[1].Key);
            Assert.False(File.Exists(indexPath));
            Assert.Equal(1, warningsAfterFirstRead);
            Assert.Equal(warningsAfterFirstRead, warningsAfterSecondRead);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("read sparse index cleanup removed blocking segment index file", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_CorruptRecordCrc_IsLogged_AndLaterValidRecordStillReturns()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            CorruptRecordPayloadByte(root, "orders", 0, 0);

            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            var message = Assert.Single(messages);
            Assert.Equal(1, message.Offset);
            Assert.Equal("order-2", message.Key);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("corrupt crc", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ApplyRetentionAsync_SegmentIndexPathReplacedByDirectory_IsLogged_AndValidSegmentStillRemains()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, maxSegmentBytes: 1, logger: logger);

            await storage.CreateTopicAsync("orders", 1, new TopicStorageConfig { MaxMessageCount = 1 });
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            ReplaceIndexFileWithDirectory(root, "orders", 0, 0);

            await storage.ApplyRetentionAsync("orders");
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            var message = Assert.Single(messages);
            Assert.Equal("order-2", message.Key);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("expected segment index file", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("found a directory", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_InvalidSparseIndexPosition_IsLogged_Cleaned_AndFallsBackToEarlierValidEntry()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, maxSegmentBytes: 1, indexIntervalBytes: 1, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            CorruptSparseIndexPosition(root, "orders", 0, 0, long.MaxValue);
            var indexPath = GetIndexPath(root, "orders", 0);

            var firstRead = await storage.ReadAsync("orders", 0, 0, 10);
            var warningsAfterFirstRead = logger.Entries.Count(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("invalid index entry", StringComparison.OrdinalIgnoreCase));
            var secondRead = await storage.ReadAsync("orders", 0, 0, 10);
            var warningsAfterSecondRead = logger.Entries.Count(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("invalid index entry", StringComparison.OrdinalIgnoreCase));

            Assert.Equal(2, firstRead.Count);
            Assert.Equal(2, secondRead.Count);
            Assert.Equal("order-1", firstRead[0].Key);
            Assert.Equal("order-2", firstRead[1].Key);
            Assert.False(File.Exists(indexPath));
            Assert.Equal(1, warningsAfterFirstRead);
            Assert.Equal(warningsAfterFirstRead, warningsAfterSecondRead);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("read sparse index cleanup removed blocking segment index file", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_LockedSparseIndexFile_IsLoggedOnce_AndLaterReadDoesNotRepeatWarning()
    {
        var root = CreateTempDirectory();
        FileStream? lockedIndex = null;
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, maxSegmentBytes: 1, indexIntervalBytes: 1, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));

            var indexPath = GetIndexPath(root, "orders", 0);
            lockedIndex = new FileStream(indexPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            var firstRead = await storage.ReadAsync("orders", 0, 0, 10);
            var corruptWarningsAfterFirstRead = logger.Entries.Count(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("ignored corrupt sparse index", StringComparison.OrdinalIgnoreCase));
            var cleanupWarningsAfterFirstRead = logger.Entries.Count(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("failed to remove blocking segment index file", StringComparison.OrdinalIgnoreCase));

            var secondRead = await storage.ReadAsync("orders", 0, 0, 10);
            var corruptWarningsAfterSecondRead = logger.Entries.Count(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("ignored corrupt sparse index", StringComparison.OrdinalIgnoreCase));
            var cleanupWarningsAfterSecondRead = logger.Entries.Count(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("failed to remove blocking segment index file", StringComparison.OrdinalIgnoreCase));

            Assert.Equal(2, firstRead.Count);
            Assert.Equal(2, secondRead.Count);
            Assert.True(File.Exists(indexPath));
            Assert.Equal(1, corruptWarningsAfterFirstRead);
            Assert.Equal(corruptWarningsAfterFirstRead, corruptWarningsAfterSecondRead);
            Assert.Equal(1, cleanupWarningsAfterFirstRead);
            Assert.Equal(cleanupWarningsAfterFirstRead, cleanupWarningsAfterSecondRead);
        }
        finally
        {
            lockedIndex?.Dispose();
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_InvalidRecordLength_IsLogged_AndEarlierValidMessagesStillReturn()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
            await storage.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            CorruptRecordLength(root, "orders", 0, 1, 100_000_001);

            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            var message = Assert.Single(messages);
            Assert.Equal(0, message.Offset);
            Assert.Equal("order-1", message.Key);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("invalid record length", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InitializeAsync_CorruptTopicMetadata_IsLogged_AndValidTopicsStillLoad()
    {
        var root = CreateTempDirectory();
        try
        {
            await using (var seed = new FileBasedStorageProvider(root))
            {
                await seed.CreateTopicAsync("valid-topic", 1, TopicStorageConfig.Default);
                await seed.CreateTopicAsync("corrupt-topic", 1, TopicStorageConfig.Default);
            }

            await File.WriteAllTextAsync(
                Path.Combine(root, "corrupt-topic", "topic-meta.json"),
                "{not-json");

            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.InitializeAsync();
            var topics = await storage.ListTopicsAsync();

            Assert.Contains("valid-topic", topics);
            Assert.DoesNotContain("corrupt-topic", topics);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("initialize skipped corrupt topic metadata", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task CommitOffsetAsync_CorruptOffsetFile_IsLogged_AndOverwritten()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await File.WriteAllTextAsync(GetOffsetsPath(root, "orders", "group-a"), "{not-json");

            await storage.CommitOffsetAsync("group-a", "orders", 0, 42);
            var committed = await storage.GetCommittedOffsetAsync("group-a", "orders", 0);

            Assert.Equal(42, committed);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("commit offset", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt consumer offset document", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task GetCommittedOffsetAsync_CorruptOffsetFile_IsLogged_AndReturnsMinusOne()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await File.WriteAllTextAsync(GetOffsetsPath(root, "orders", "group-b"), "{not-json");

            var committed = await storage.GetCommittedOffsetAsync("group-b", "orders", 0);

            Assert.Equal(-1, committed);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("read committed offset", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt consumer offset document", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ListConsumerGroupOffsetsAsync_InvalidOffsetDocument_IsLogged_AndValidTopicsStillReturn()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            await storage.CreateTopicAsync("payments", 1, TopicStorageConfig.Default);
            await storage.CommitOffsetAsync("group-c", "orders", 0, 7);
            await File.WriteAllTextAsync(GetOffsetsPath(root, "payments", "group-c"), "{\"bad\":11}");

            var offsets = await storage.ListConsumerGroupOffsetsAsync("group-c");

            var offset = Assert.Single(offsets);
            Assert.Equal("orders", offset.Topic);
            Assert.Equal(7, offset.CommittedOffset);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("invalid partition entry", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InitializeAsync_CorruptPersistedHeaders_IsLogged_AndRecoveryStillFindsLatestOffset()
    {
        var root = CreateTempDirectory();
        try
        {
            await using (var seed = new FileBasedStorageProvider(root))
            {
                await seed.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
                await seed.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
                await seed.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            }

            CorruptRecordHeaders(root, "orders", 0, 1);

            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.InitializeAsync();
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(1, latestOffset);
            Assert.Equal(2, messages.Count);
            Assert.True(messages[1].Headers == null || messages[1].Headers.Count == 0);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("invalid headers", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InitializeAsync_CorruptPersistedRecord_IsLogged_AndRecoveryStillFindsLaterValidRecord()
    {
        var root = CreateTempDirectory();
        try
        {
            await using (var seed = new FileBasedStorageProvider(root))
            {
                await seed.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
                await seed.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
                await seed.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            }

            CorruptRecordTimestamp(root, "orders", 0, 0);

            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.InitializeAsync();
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(1, latestOffset);
            var message = Assert.Single(messages);
            Assert.Equal(1, message.Offset);
            Assert.Equal("order-2", message.Key);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("skipped corrupt record", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InitializeAsync_TruncatedTailRecord_IsLogged_AndRecoveryFallsBackToLastValidOffset()
    {
        var root = CreateTempDirectory();
        try
        {
            await using (var seed = new FileBasedStorageProvider(root))
            {
                await seed.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
                await seed.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
                await seed.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            }

            TruncateRecordTail(root, "orders", 0, 1, 8);

            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.InitializeAsync();
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(0, latestOffset);
            var message = Assert.Single(messages);
            Assert.Equal(0, message.Offset);
            Assert.Equal("order-1", message.Key);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("truncated record data", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InitializeAsync_CorruptRecordCrc_IsLogged_AndRecoveryStillFindsLaterValidRecord()
    {
        var root = CreateTempDirectory();
        try
        {
            await using (var seed = new FileBasedStorageProvider(root))
            {
                await seed.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
                await seed.AppendAsync("orders", 0, CreateStoredMessage("order-1", "created", "evt-1"));
                await seed.AppendAsync("orders", 0, CreateStoredMessage("order-2", "updated", "evt-2"));
            }

            CorruptRecordPayloadByte(root, "orders", 0, 0);

            var logger = new TestLogger<FileBasedStorageProvider>();
            await using var storage = new FileBasedStorageProvider(root, logger: logger);

            await storage.InitializeAsync();
            var latestOffset = await storage.GetLatestOffsetAsync("orders", 0);
            var messages = await storage.ReadAsync("orders", 0, 0, 10);

            Assert.Equal(1, latestOffset);
            var message = Assert.Single(messages);
            Assert.Equal(1, message.Offset);
            Assert.Equal("order-2", message.Key);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("corrupt crc", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-file-storage-provider-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static StoredMessage CreateStoredMessage(string key, string eventType, string eventId)
        => new()
        {
            Key = key,
            Value = JsonSerializer.SerializeToUtf8Bytes(new { key, eventType }),
            Headers = new Dictionary<string, string> { ["trace-id"] = eventId },
            Timestamp = DateTime.UtcNow,
            EventType = eventType,
            EventId = eventId
        };

    private static void CorruptRecordHeaders(string root, string topic, int partition, int recordIndex)
    {
        var logPath = Path.Combine(root, topic, $"partition-{partition}", "segment-0.log");
        using var stream = new FileStream(logPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        for (var currentIndex = 0; currentIndex <= recordIndex; currentIndex++)
        {
            var recordStart = stream.Position;
            var totalLength = ReadInt32BigEndian(stream);
            var recordBytes = new byte[totalLength];
            ReadExactly(stream, recordBytes);

            if (currentIndex != recordIndex)
            {
                continue;
            }

            using var record = new MemoryStream(recordBytes, writable: true);
            record.Position = 16;
            SkipString(record);
            SkipBytes(record);

            var headersLength = ReadInt32BigEndian(record);
            if (headersLength <= 0)
            {
                throw new InvalidOperationException("Expected persisted headers to exist before corruption.");
            }

            var headerOffset = (int)record.Position;
            for (var i = 0; i < headersLength; i++)
            {
                recordBytes[headerOffset + i] = (byte)'x';
            }

            UpdateRecordCrc(recordBytes);
            stream.Position = recordStart + 4;
            stream.Write(recordBytes, 0, recordBytes.Length);
            return;
        }

        throw new InvalidOperationException($"Record index {recordIndex} was not found in persisted segment data.");
    }

    private static void CorruptRecordTimestamp(string root, string topic, int partition, int recordIndex)
    {
        var logPath = Path.Combine(root, topic, $"partition-{partition}", "segment-0.log");
        using var stream = new FileStream(logPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        for (var currentIndex = 0; currentIndex <= recordIndex; currentIndex++)
        {
            var recordStart = stream.Position;
            var totalLength = ReadInt32BigEndian(stream);
            var recordBytes = new byte[totalLength];
            ReadExactly(stream, recordBytes);

            if (currentIndex != recordIndex)
            {
                continue;
            }

            BinaryPrimitives.WriteInt64BigEndian(recordBytes.AsSpan(8, 8), long.MaxValue);
            UpdateRecordCrc(recordBytes);
            stream.Position = recordStart + 4;
            stream.Write(recordBytes, 0, recordBytes.Length);
            return;
        }

        throw new InvalidOperationException($"Record index {recordIndex} was not found in persisted segment data.");
    }

    private static void CorruptRecordValueLength(string root, string topic, int partition, int recordIndex)
    {
        var logPath = Path.Combine(root, topic, $"partition-{partition}", "segment-0.log");
        using var stream = new FileStream(logPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        for (var currentIndex = 0; currentIndex <= recordIndex; currentIndex++)
        {
            var recordStart = stream.Position;
            var totalLength = ReadInt32BigEndian(stream);
            var recordBytes = new byte[totalLength];
            ReadExactly(stream, recordBytes);

            if (currentIndex != recordIndex)
            {
                continue;
            }

            using var record = new MemoryStream(recordBytes, writable: true);
            record.Position = 16;
            SkipString(record);

            var valueLengthOffset = (int)record.Position;
            var valueLength = ReadInt32BigEndian(record);
            if (valueLength <= 0)
            {
                throw new InvalidOperationException("Expected persisted value bytes to exist before corruption.");
            }

            BinaryPrimitives.WriteInt32BigEndian(recordBytes.AsSpan(valueLengthOffset, 4), recordBytes.Length);
            UpdateRecordCrc(recordBytes);
            stream.Position = recordStart + 4;
            stream.Write(recordBytes, 0, recordBytes.Length);
            return;
        }

        throw new InvalidOperationException($"Record index {recordIndex} was not found in persisted segment data.");
    }

    private static void CorruptRecordLength(string root, string topic, int partition, int recordIndex, int invalidLength)
    {
        var logPath = Path.Combine(root, topic, $"partition-{partition}", "segment-0.log");
        using var stream = new FileStream(logPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        for (var currentIndex = 0; currentIndex <= recordIndex; currentIndex++)
        {
            var recordStart = stream.Position;
            var totalLength = ReadInt32BigEndian(stream);
            var recordBytes = new byte[totalLength];
            ReadExactly(stream, recordBytes);

            if (currentIndex != recordIndex)
            {
                continue;
            }

            stream.Position = recordStart;
            WriteInt32BigEndian(stream, invalidLength);
            return;
        }

        throw new InvalidOperationException($"Record index {recordIndex} was not found in persisted segment data.");
    }

    private static void CorruptRecordPayloadByte(string root, string topic, int partition, int recordIndex)
    {
        var logPath = Path.Combine(root, topic, $"partition-{partition}", "segment-0.log");
        using var stream = new FileStream(logPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        for (var currentIndex = 0; currentIndex <= recordIndex; currentIndex++)
        {
            var recordStart = stream.Position;
            var totalLength = ReadInt32BigEndian(stream);
            var recordBytes = new byte[totalLength];
            ReadExactly(stream, recordBytes);

            if (currentIndex != recordIndex)
            {
                continue;
            }

            if (recordBytes.Length < 8)
            {
                throw new InvalidOperationException("Persisted record is too small to corrupt payload without touching framing.");
            }

            recordBytes[recordBytes.Length - 5] ^= 0x01;
            stream.Position = recordStart + 4;
            stream.Write(recordBytes, 0, recordBytes.Length);
            return;
        }

        throw new InvalidOperationException($"Record index {recordIndex} was not found in persisted segment data.");
    }

    private static void TruncateRecordTail(string root, string topic, int partition, int recordIndex, int bytesToTrim)
    {
        var logPath = Path.Combine(root, topic, $"partition-{partition}", "segment-0.log");
        using var stream = new FileStream(logPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        for (var currentIndex = 0; currentIndex <= recordIndex; currentIndex++)
        {
            var recordStart = stream.Position;
            var totalLength = ReadInt32BigEndian(stream);
            var recordBytes = new byte[totalLength];
            ReadExactly(stream, recordBytes);

            if (currentIndex != recordIndex)
            {
                continue;
            }

            var targetLength = recordStart + 4 + totalLength - bytesToTrim;
            if (targetLength <= recordStart + 4)
            {
                throw new InvalidOperationException("Truncation would remove the entire record body.");
            }

            stream.SetLength(targetLength);
            return;
        }

        throw new InvalidOperationException($"Record index {recordIndex} was not found in persisted segment data.");
    }

    private static void TruncateSparseIndexTail(string root, string topic, int partition, int bytesToTrim)
    {
        var idxPath = GetIndexPath(root, topic, partition);
        using var stream = new FileStream(idxPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        if (stream.Length <= bytesToTrim)
        {
            throw new InvalidOperationException("Sparse index is too small to truncate by the requested amount.");
        }

        stream.SetLength(stream.Length - bytesToTrim);
    }

    private static void CorruptSparseIndexPosition(string root, string topic, int partition, int entryIndex, long invalidPosition)
    {
        var idxPath = GetIndexPath(root, topic, partition);
        using var stream = new FileStream(idxPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        var entryOffset = entryIndex * 16L;
        if (entryOffset + 16 > stream.Length)
        {
            throw new InvalidOperationException($"Index entry {entryIndex} was not found in persisted sparse index data.");
        }

        stream.Position = entryOffset + 8;
        WriteInt64BigEndian(stream, invalidPosition);
    }

    private static void ReplaceIndexFileWithDirectory(string root, string topic, int partition, long baseOffset)
    {
        var idxPath = Path.Combine(root, topic, $"partition-{partition}", $"segment-{baseOffset}.idx");
        File.Delete(idxPath);
        Directory.CreateDirectory(idxPath);
    }

    private static void ReplaceSegmentPathWithDirectory(string root, string topic, int partition, long baseOffset, string extension)
    {
        var path = Path.Combine(root, topic, $"partition-{partition}", $"segment-{baseOffset}{extension}");
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        Directory.CreateDirectory(path);
    }

    private static void DisposeActiveIndexStream(FileBasedStorageProvider storage, string topic, int partition)
    {
        var topicsField = typeof(FileBasedStorageProvider).GetField("_topics", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(topicsField);

        var topics = topicsField!.GetValue(storage);
        Assert.NotNull(topics);

        var tryGetValue = topics!.GetType().GetMethod("TryGetValue");
        Assert.NotNull(tryGetValue);

        var arguments = new object?[] { topic, null };
        var found = (bool)tryGetValue!.Invoke(topics, arguments)!;
        Assert.True(found);
        Assert.NotNull(arguments[1]);

        var topicState = arguments[1]!;
        var partitionsField = topicState.GetType().GetField("_partitions", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(partitionsField);

        var partitions = partitionsField!.GetValue(topicState) as Array;
        Assert.NotNull(partitions);

        var partitionLog = partitions!.GetValue(partition);
        Assert.NotNull(partitionLog);

        var activeIdxField = partitionLog!.GetType().GetField("_activeIdx", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(activeIdxField);

        var activeIdx = activeIdxField!.GetValue(partitionLog) as FileStream;
        Assert.NotNull(activeIdx);
        activeIdx!.Dispose();
    }

    private static void ReplaceActiveLogWithThrowOnFlush(FileBasedStorageProvider storage, string topic, int partition)
    {
        var topicsField = typeof(FileBasedStorageProvider).GetField("_topics", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(topicsField);

        var topics = topicsField!.GetValue(storage);
        Assert.NotNull(topics);

        var tryGetValue = topics!.GetType().GetMethod("TryGetValue");
        Assert.NotNull(tryGetValue);

        var arguments = new object?[] { topic, null };
        var found = (bool)tryGetValue!.Invoke(topics, arguments)!;
        Assert.True(found);
        Assert.NotNull(arguments[1]);

        var topicState = arguments[1]!;
        var partitionsField = topicState.GetType().GetField("_partitions", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(partitionsField);

        var partitions = partitionsField!.GetValue(topicState) as Array;
        Assert.NotNull(partitions);

        var partitionLog = partitions!.GetValue(partition);
        Assert.NotNull(partitionLog);

        var activeLogField = partitionLog!.GetType().GetField("_activeLog", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(activeLogField);

        var activeLog = activeLogField!.GetValue(partitionLog) as FileStream;
        Assert.NotNull(activeLog);

        var path = activeLog!.Name;
        var position = activeLog.Position;
        activeLog.Dispose();
        var replacement = new ThrowOnFlushFileStream(path);
        replacement.Seek(position, SeekOrigin.Begin);
        activeLogField.SetValue(partitionLog, replacement);
    }

    private sealed class ThrowOnFlushFileStream(string path) : FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)
    {
        private bool _throwOnNextFlush = true;

        public override void Flush()
        {
            if (_throwOnNextFlush)
            {
                _throwOnNextFlush = false;
                throw new IOException("Injected flush failure for reliability regression coverage.");
            }

            base.Flush();
        }
    }

    private static void SkipString(MemoryStream stream)
    {
        var length = ReadInt32BigEndian(stream);
        if (length > 0)
        {
            stream.Position += length;
        }
    }

    private static void SkipBytes(MemoryStream stream)
    {
        var length = ReadInt32BigEndian(stream);
        if (length > 0)
        {
            stream.Position += length;
        }
    }

    private static int ReadInt32BigEndian(Stream stream)
    {
        Span<byte> buffer = stackalloc byte[4];
        ReadExactly(stream, buffer);
        return BinaryPrimitives.ReadInt32BigEndian(buffer);
    }

    private static void WriteInt32BigEndian(Stream stream, int value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buffer, value);
        stream.Write(buffer);
    }

    private static void WriteInt64BigEndian(Stream stream, long value)
    {
        Span<byte> buffer = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(buffer, value);
        stream.Write(buffer);
    }

    private static string GetIndexPath(string root, string topic, int partition)
        => Path.Combine(root, topic, $"partition-{partition}", "segment-0.idx");

    private static void UpdateRecordCrc(byte[] recordBytes)
    {
        var crc = ComputeSimpleCrc(recordBytes, 0, recordBytes.Length - 4);
        BinaryPrimitives.WriteInt32BigEndian(recordBytes.AsSpan(recordBytes.Length - 4, 4), crc);
    }

    private static int ComputeSimpleCrc(byte[] data, int offset, int length)
    {
        uint a = 1;
        uint b = 0;
        for (var i = offset; i < offset + length; i++)
        {
            a = (a + data[i]) % 65521;
            b = (b + a) % 65521;
        }

        return (int)((b << 16) | a);
    }

    private static void ReadExactly(Stream stream, Span<byte> buffer)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var count = stream.Read(buffer[read..]);
            if (count == 0)
            {
                throw new EndOfStreamException("Unexpected end of stream while reading persisted segment data.");
            }

            read += count;
        }
    }

    private static void ReadExactly(Stream stream, byte[] buffer)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var count = stream.Read(buffer, read, buffer.Length - read);
            if (count == 0)
            {
                throw new EndOfStreamException("Unexpected end of stream while reading persisted segment data.");
            }

            read += count;
        }
    }

    private static string GetOffsetsPath(string root, string topic, string consumerGroup)
        => Path.Combine(root, topic, "__consumer_offsets", consumerGroup + ".json");
}