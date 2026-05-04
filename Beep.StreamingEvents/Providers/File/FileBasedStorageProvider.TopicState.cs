using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class FileBasedStorageProvider
    {
        private sealed class TopicState : IDisposable
        {
            public string TopicName { get; }
            public int PartitionCount { get; }
            public TopicStorageConfig Config { get; }
            public DateTime CreatedAt { get; }

            private readonly string _topicDir;
            private readonly FilePartitionLog[] _partitions;
            private readonly string _offsetsDir;
            private readonly long _maxSegmentBytes;
            private readonly int _indexIntervalBytes;
            private readonly ILogger<FileBasedStorageProvider>? _logger;

            public TopicState(
                string topicDir,
                string topicName,
                int partitionCount,
                TopicStorageConfig config,
                DateTime createdAt,
                long maxSegmentBytes,
                int indexIntervalBytes,
                ILogger<FileBasedStorageProvider>? logger)
            {
                _topicDir = topicDir;
                TopicName = topicName;
                PartitionCount = partitionCount;
                Config = config;
                CreatedAt = createdAt;
                _maxSegmentBytes = maxSegmentBytes;
                _indexIntervalBytes = indexIntervalBytes;
                _partitions = new FilePartitionLog[partitionCount];
                _offsetsDir = Path.Combine(topicDir, "__consumer_offsets");
                _logger = logger;
            }

            public void InitializePartitions()
            {
                Directory.CreateDirectory(_offsetsDir);
                for (var i = 0; i < PartitionCount; i++)
                {
                    var partDir = Path.Combine(_topicDir, $"partition-{i}");
                    Directory.CreateDirectory(partDir);
                    _partitions[i] = new FilePartitionLog(partDir, TopicName, i, _maxSegmentBytes, _indexIntervalBytes, _logger);
                }
            }

            public void RecoverPartitions()
            {
                Directory.CreateDirectory(_offsetsDir);
                for (var i = 0; i < PartitionCount; i++)
                {
                    var partDir = Path.Combine(_topicDir, $"partition-{i}");
                    Directory.CreateDirectory(partDir);
                    _partitions[i] = new FilePartitionLog(partDir, TopicName, i, _maxSegmentBytes, _indexIntervalBytes, _logger);
                    _partitions[i].Recover();
                }
            }

            public FilePartitionLog GetPartition(int partition)
            {
                if (partition < 0 || partition >= PartitionCount)
                    throw new ArgumentOutOfRangeException(nameof(partition), $"Partition {partition} out of range [0..{PartitionCount - 1}].");

                return _partitions[partition];
            }

            public void CommitOffset(string consumerGroup, int partition, long offset)
            {
                var path = Path.Combine(_offsetsDir, $"{SanitizeName(consumerGroup)}.json");
                Dictionary<string, long> offsets;

                lock (_offsetsDir)
                {
                    if (File.Exists(path))
                    {
                        offsets = TryReadOffsets(path, "commit offset")
                                  ?? new Dictionary<string, long>();
                    }
                    else
                    {
                        offsets = new Dictionary<string, long>();
                    }

                    offsets[$"{partition}"] = offset;
                    WriteJsonDocumentAtomic(path, offsets);
                }
            }

            public long GetCommittedOffset(string consumerGroup, int partition)
            {
                var path = Path.Combine(_offsetsDir, $"{SanitizeName(consumerGroup)}.json");
                if (!File.Exists(path))
                    return -1L;

                var offsets = TryReadOffsets(path, "read committed offset");
                return offsets != null && offsets.TryGetValue($"{partition}", out var offset) ? offset : -1L;
            }

            public IReadOnlyList<(int Partition, long Offset)> GetAllOffsetsForGroup(string consumerGroup)
            {
                var path = Path.Combine(_offsetsDir, $"{SanitizeName(consumerGroup)}.json");
                if (!File.Exists(path))
                    return Array.Empty<(int, long)>();

                var offsets = TryReadOffsets(path, "list consumer group offsets");
                if (offsets == null)
                    return Array.Empty<(int, long)>();

                var results = new List<(int Partition, long Offset)>(offsets.Count);
                foreach (var kvp in offsets)
                {
                    if (!int.TryParse(kvp.Key, out var partition))
                    {
                        _logger?.LogWarning(
                            "File storage provider list consumer group offsets skipped invalid partition entry {PartitionKey} in {OffsetsPath} for topic {Topic}",
                            kvp.Key,
                            path,
                            TopicName);
                        continue;
                    }

                    results.Add((partition, kvp.Value));
                }

                return results;
            }

            public IReadOnlyList<(string ConsumerGroup, int Partition, long Offset)> GetAllOffsets()
            {
                if (!Directory.Exists(_offsetsDir))
                    return Array.Empty<(string, int, long)>();

                var results = new List<(string ConsumerGroup, int Partition, long Offset)>();
                foreach (var path in Directory.EnumerateFiles(_offsetsDir, "*.json"))
                {
                    var offsets = TryReadOffsets(path, "list consumer group offsets");
                    if (offsets == null)
                        continue;

                    var consumerGroup = Path.GetFileNameWithoutExtension(path);
                    foreach (var kvp in offsets)
                    {
                        if (!int.TryParse(kvp.Key, out var partition))
                        {
                            _logger?.LogWarning(
                                "File storage provider list consumer group offsets skipped invalid partition entry {PartitionKey} in {OffsetsPath} for topic {Topic}",
                                kvp.Key,
                                path,
                                TopicName);
                            continue;
                        }

                        results.Add((consumerGroup, partition, kvp.Value));
                    }
                }

                return results;
            }

            private Dictionary<string, long>? TryReadOffsets(string path, string operation)
            {
                try
                {
                    return ReadJsonDocument<Dictionary<string, long>>(path);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "File storage provider {Operation} skipped corrupt consumer offset document at {OffsetsPath} for topic {Topic}",
                        operation,
                        path,
                        TopicName);
                    return null;
                }
            }

            private static string SanitizeName(string name) =>
                CrossPlatformPath.SanitizeName(name);

            public void Dispose()
            {
                foreach (var partition in _partitions)
                    partition?.Dispose();
            }
        }
    }
}