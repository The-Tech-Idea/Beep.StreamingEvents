using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class FileBasedStorageProvider
    {
        public Task CreateTopicAsync(string topic, int partitionCount, TopicStorageConfig config, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(topic))
                throw new ArgumentException("Topic name cannot be empty.", nameof(topic));
            if (partitionCount < 1)
                throw new ArgumentOutOfRangeException(nameof(partitionCount), "Must be at least 1.");

            cancellationToken.ThrowIfCancellationRequested();

            config ??= TopicStorageConfig.Default;
            var topicDir = Path.Combine(_dataDir, SanitizeName(topic));
            Directory.CreateDirectory(topicDir);

            var state = new TopicState(
                topicDir,
                topic,
                partitionCount,
                config,
                DateTime.UtcNow,
                _maxSegmentBytes,
                _indexIntervalBytes,
                _logger);
            state.InitializePartitions();

            var meta = new TopicMeta
            {
                TopicName = topic,
                PartitionCount = partitionCount,
                Config = config,
                CreatedAt = state.CreatedAt
            };
            WriteJsonDocumentAtomic(Path.Combine(topicDir, "topic-meta.json"), meta, cancellationToken);

            _topics[topic] = state;
            return Task.CompletedTask;
        }

        public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (_topics.TryRemove(topic, out var state))
            {
                state.Dispose();
                var dir = Path.Combine(_dataDir, SanitizeName(topic));
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }

            return Task.CompletedTask;
        }

        public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default)
            => Task.FromResult(_topics.ContainsKey(topic));

        public Task<IReadOnlyList<string>> ListTopicsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(_topics.Keys.ToList());

        public Task<StoredTopicMetadata> GetTopicMetadataAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topics.TryGetValue(topic, out var state))
                return Task.FromResult<StoredTopicMetadata>(null);

            var hwms = new Dictionary<int, long>();
            for (var i = 0; i < state.PartitionCount; i++)
                hwms[i] = state.GetPartition(i).LatestOffset;

            return Task.FromResult(new StoredTopicMetadata
            {
                TopicName = topic,
                PartitionCount = state.PartitionCount,
                Config = state.Config,
                CreatedAt = state.CreatedAt,
                PartitionHighWatermarks = hwms
            });
        }
    }
}