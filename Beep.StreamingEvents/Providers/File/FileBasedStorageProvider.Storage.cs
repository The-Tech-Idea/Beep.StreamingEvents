using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class FileBasedStorageProvider
    {
        public Task<long> AppendAsync(string topic, int partition, StoredMessage message, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            var log = state.GetPartition(partition);
            var offset = log.Append(message);
            return Task.FromResult(offset);
        }

        public Task<long> AppendBatchAsync(string topic, int partition, IReadOnlyList<StoredMessage> messages, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            var log = state.GetPartition(partition);
            long lastOffset = -1;
            foreach (var msg in messages)
                lastOffset = log.Append(msg);

            return Task.FromResult(lastOffset);
        }

        public Task<IReadOnlyList<StoredMessage>> ReadAsync(string topic, int partition, long fromOffset, int maxCount, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            var log = state.GetPartition(partition);
            return Task.FromResult(log.Read(fromOffset, maxCount));
        }

        public Task<long> GetLatestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            return Task.FromResult(state.GetPartition(partition).LatestOffset);
        }

        public Task<long> GetEarliestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            return Task.FromResult(state.GetPartition(partition).EarliestOffset);
        }

        public Task CommitOffsetAsync(string consumerGroup, string topic, int partition, long offset, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            state.CommitOffset(consumerGroup, partition, offset);
            return Task.CompletedTask;
        }

        public Task<long> GetCommittedOffsetAsync(string consumerGroup, string topic, int partition, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            return Task.FromResult(state.GetCommittedOffset(consumerGroup, partition));
        }

        public Task<IReadOnlyList<ConsumerGroupOffsetInfo>> ListConsumerGroupOffsetsAsync(string consumerGroup, CancellationToken cancellationToken = default)
        {
            var result = new List<ConsumerGroupOffsetInfo>();
            foreach (var kvp in _topics)
            {
                if (string.IsNullOrWhiteSpace(consumerGroup))
                {
                    var offsets = kvp.Value.GetAllOffsets();
                    foreach (var (group, part, off) in offsets)
                    {
                        result.Add(new ConsumerGroupOffsetInfo
                        {
                            ConsumerGroup = group,
                            Topic = kvp.Key,
                            Partition = part,
                            CommittedOffset = off
                        });
                    }
                }
                else
                {
                    var offsets = kvp.Value.GetAllOffsetsForGroup(consumerGroup);
                    foreach (var (part, off) in offsets)
                    {
                        result.Add(new ConsumerGroupOffsetInfo
                        {
                            ConsumerGroup = consumerGroup,
                            Topic = kvp.Key,
                            Partition = part,
                            CommittedOffset = off
                        });
                    }
                }
            }

            return Task.FromResult<IReadOnlyList<ConsumerGroupOffsetInfo>>(result);
        }

        public Task<IReadOnlyList<HotSegmentDescriptor>> ListSegmentsAsync(string topic, int partition, CancellationToken cancellationToken = default)
        {
            var state = GetState(topic);
            return Task.FromResult<IReadOnlyList<HotSegmentDescriptor>>(
                state.GetPartition(partition).GetClosedSegments(topic, partition));
        }

        public Task ApplyRetentionAsync(string topic, CancellationToken cancellationToken = default)
        {
            if (!_topics.TryGetValue(topic, out var state))
                return Task.CompletedTask;

            if (!state.Config.HasRetentionPolicy && !state.Config.IsCompacted)
                return Task.CompletedTask;

            for (var partition = 0; partition < state.PartitionCount; partition++)
            {
                if (state.Config.RetentionPeriod.HasValue)
                {
                    var cutoff = DateTime.UtcNow - state.Config.RetentionPeriod.Value;
                    state.GetPartition(partition).PurgeOlderThan(cutoff);
                }

                if (state.Config.MaxMessageCount.HasValue)
                    state.GetPartition(partition).PurgeByCount(state.Config.MaxMessageCount.Value);

                if (state.Config.IsCompacted)
                    state.GetPartition(partition).Compact();
            }

            if (state.Config.MaxSizeBytes.HasValue)
            {
                long total = 0;
                for (var partition = 0; partition < state.PartitionCount; partition++)
                    total += state.GetPartition(partition).TotalSizeBytes;

                if (total > state.Config.MaxSizeBytes.Value)
                {
                    for (var partition = 0; partition < state.PartitionCount && total > state.Config.MaxSizeBytes.Value; partition++)
                    {
                        var freed = state.GetPartition(partition).PurgeOldestSegment();
                        total -= freed;
                    }
                }
            }

            return Task.CompletedTask;
        }
    }
}