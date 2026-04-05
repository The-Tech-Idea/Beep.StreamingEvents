using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-based <see cref="ICheckpointStore"/> that persists checkpoints as individual JSON files.
    /// Layout: <c>{dataDir}/checkpoints/{topic}__{partition}__{group}.json</c>
    /// </summary>
    public sealed class FileCheckpointStore : ICheckpointStore
    {
        private readonly string _dir;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FileCheckpointStore(BeepStreamConfigFile config)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "checkpoints");
            Directory.CreateDirectory(_dir);
        }

        public FileCheckpointStore(string dataDir)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "checkpoints");
            Directory.CreateDirectory(_dir);
        }

        public async Task CommitAsync(CheckpointRecord checkpoint, CancellationToken cancellationToken = default)
        {
            if (checkpoint is null) throw new ArgumentNullException(nameof(checkpoint));
            var path = FilePath(checkpoint.Topic, checkpoint.PartitionKey, checkpoint.ConsumerGroup);
            var doc = new CheckpointDoc
            {
                Topic = checkpoint.Topic,
                PartitionKey = checkpoint.PartitionKey,
                ConsumerGroup = checkpoint.ConsumerGroup,
                OffsetToken = checkpoint.OffsetToken,
                SequenceNumber = checkpoint.SequenceNumber,
                EventId = checkpoint.EventId,
                CommittedAt = checkpoint.CommittedAt.UtcDateTime
            };
            await AtomicWriteAsync(path, doc, cancellationToken).ConfigureAwait(false);
        }

        public async Task<CheckpointRecord?> GetAsync(string topic, string partitionKey, string consumerGroup, CancellationToken cancellationToken = default)
        {
            var path = FilePath(topic, partitionKey, consumerGroup);
            if (!File.Exists(path)) return null;

            var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            var doc = JsonSerializer.Deserialize<CheckpointDoc>(bytes, s_json);
            if (doc is null) return null;

            return new CheckpointRecord
            {
                Topic = doc.Topic,
                PartitionKey = doc.PartitionKey,
                ConsumerGroup = doc.ConsumerGroup,
                OffsetToken = doc.OffsetToken,
                SequenceNumber = doc.SequenceNumber,
                EventId = doc.EventId,
                CommittedAt = new DateTimeOffset(doc.CommittedAt, TimeSpan.Zero)
            };
        }

        public Task PruneAsync(DateTime olderThan, CancellationToken cancellationToken = default)
        {
            foreach (var file in Directory.EnumerateFiles(_dir, "*.json"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var doc = JsonSerializer.Deserialize<CheckpointDoc>(File.ReadAllText(file), s_json);
                    if (doc is not null && doc.CommittedAt < olderThan)
                        File.Delete(file);
                }
                catch { /* corrupt file — skip */ }
            }
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<CheckpointRecord>> ListAsync(string consumerGroup, CancellationToken cancellationToken = default)
        {
            var results = new List<CheckpointRecord>();
            foreach (var file in Directory.EnumerateFiles(_dir, "*.json"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var doc = JsonSerializer.Deserialize<CheckpointDoc>(File.ReadAllText(file), s_json);
                    if (doc is not null && string.Equals(doc.ConsumerGroup, consumerGroup, StringComparison.Ordinal))
                    {
                        results.Add(new CheckpointRecord
                        {
                            Topic = doc.Topic,
                            PartitionKey = doc.PartitionKey,
                            ConsumerGroup = doc.ConsumerGroup,
                            OffsetToken = doc.OffsetToken,
                            SequenceNumber = doc.SequenceNumber,
                            EventId = doc.EventId,
                            CommittedAt = new DateTimeOffset(doc.CommittedAt, TimeSpan.Zero)
                        });
                    }
                }
                catch { /* corrupt file — skip */ }
            }
            return Task.FromResult<IReadOnlyList<CheckpointRecord>>(results);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string FilePath(string topic, string partition, string group) =>
            Path.Combine(_dir, $"{Sanitize(topic)}__{Sanitize(partition)}__{Sanitize(group)}.json");

        private static string Sanitize(string name) =>
            CrossPlatformPath.SanitizeName(name);

        private static async Task AtomicWriteAsync<T>(string path, T value, CancellationToken ct)
        {
            var tmp = path + ".tmp";
            var bytes = JsonSerializer.SerializeToUtf8Bytes(value, s_json);
            await File.WriteAllBytesAsync(tmp, bytes, ct).ConfigureAwait(false);
            File.Move(tmp, path, overwrite: true);
        }

        private sealed class CheckpointDoc
        {
            public string Topic { get; set; }
            public string PartitionKey { get; set; }
            public string ConsumerGroup { get; set; }
            public string OffsetToken { get; set; }
            public long SequenceNumber { get; set; }
            public string EventId { get; set; }
            public DateTime CommittedAt { get; set; }
        }
    }
}
