using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-based <see cref="IOffsetSeeker"/> for consumer offset management.
    /// Layout: <c>{dataDir}/offsets/{topic}__{group}__{partition}.json</c>
    /// and <c>{dataDir}/offset_bounds/{topic}__{partition}.json</c>.
    /// </summary>
    public sealed class FileOffsetSeeker : IOffsetSeeker
    {
        private readonly string _offsetDir;
        private readonly string _boundsDir;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FileOffsetSeeker(BeepStreamConfigFile config)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _offsetDir = Path.Combine(root, "offsets");
            _boundsDir = Path.Combine(root, "offset_bounds");
            Directory.CreateDirectory(_offsetDir);
            Directory.CreateDirectory(_boundsDir);
        }

        public FileOffsetSeeker(string dataDir)
        {
            _offsetDir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "offsets");
            _boundsDir = Path.Combine(dataDir, "offset_bounds");
            Directory.CreateDirectory(_offsetDir);
            Directory.CreateDirectory(_boundsDir);
        }

        // ── IOffsetSeeker ─────────────────────────────────────────────────────

        public Task SeekAsync(SeekRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            foreach (var partition in request.Partitions)
            {
                long targetOffset = request.Target switch
                {
                    OffsetResetTarget.Earliest => GetMinOffset(request.Topic, partition),
                    OffsetResetTarget.Latest => GetMaxOffset(request.Topic, partition),
                    OffsetResetTarget.SpecificOffset => request.SpecificOffset ?? 0,
                    OffsetResetTarget.Timestamp => 0,
                    _ => 0
                };

                WriteOffset(request.Topic, request.ConsumerGroup, partition, targetOffset);
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<SeekResult>> SeekToTimestampAsync(
            SeekToTimestampRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            var results = new List<SeekResult>();
            foreach (var partition in request.Partitions)
            {
                var previous = ReadOffset(request.Topic, request.ConsumerGroup, partition);
                var target = GetMinOffset(request.Topic, partition);
                WriteOffset(request.Topic, request.ConsumerGroup, partition, target);

                results.Add(new SeekResult(request.Topic, partition, target, previous, true));
            }

            return Task.FromResult<IReadOnlyList<SeekResult>>(results);
        }

        public Task SeekToBeginningAsync(
            string topic, IReadOnlyList<int> partitions, CancellationToken cancellationToken = default)
        {
            foreach (var partition in partitions)
            {
                var min = GetMinOffset(topic, partition);
                WriteOffset(topic, string.Empty, partition, min);
            }
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<SeekResult>> SeekToEndAsync(
            string topic, IReadOnlyList<int> partitions, CancellationToken cancellationToken = default)
        {
            var results = new List<SeekResult>();
            foreach (var partition in partitions)
            {
                var previous = ReadOffset(topic, string.Empty, partition);
                var max = GetMaxOffset(topic, partition);
                WriteOffset(topic, string.Empty, partition, max);

                results.Add(new SeekResult(topic, partition, max, previous, true));
            }

            return Task.FromResult<IReadOnlyList<SeekResult>>(results);
        }

        // ── Setup helper ──────────────────────────────────────────────────────

        /// <summary>Registers known partition bounds for SeekToBeginning/SeekToEnd.</summary>
        public void SetPartitionBounds(string topic, int partition, long minOffset, long maxOffset)
        {
            var path = GetBoundsPath(topic, partition);
            AtomicWrite(path, new BoundsDoc { MinOffset = minOffset, MaxOffset = maxOffset });
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private void WriteOffset(string topic, string consumerGroup, int partition, long offset)
        {
            var path = GetOffsetPath(topic, consumerGroup, partition);
            AtomicWrite(path, new OffsetDoc { CurrentOffset = offset });
        }

        private long ReadOffset(string topic, string consumerGroup, int partition)
        {
            var path = GetOffsetPath(topic, consumerGroup, partition);
            if (!File.Exists(path)) return 0;
            var json = File.ReadAllText(path);
            var doc = JsonSerializer.Deserialize<OffsetDoc>(json);
            return doc?.CurrentOffset ?? 0;
        }

        private long GetMinOffset(string topic, int partition)
        {
            var path = GetBoundsPath(topic, partition);
            if (!File.Exists(path)) return 0;
            var json = File.ReadAllText(path);
            var doc = JsonSerializer.Deserialize<BoundsDoc>(json);
            return doc?.MinOffset ?? 0;
        }

        private long GetMaxOffset(string topic, int partition)
        {
            var path = GetBoundsPath(topic, partition);
            if (!File.Exists(path)) return 0;
            var json = File.ReadAllText(path);
            var doc = JsonSerializer.Deserialize<BoundsDoc>(json);
            return doc?.MaxOffset ?? 0;
        }

        private string GetOffsetPath(string topic, string consumerGroup, int partition)
        {
            var key = $"{CrossPlatformPath.SanitizeName(topic)}__{CrossPlatformPath.SanitizeName(consumerGroup ?? string.Empty)}__{partition}";
            return Path.Combine(_offsetDir, key + ".json");
        }

        private string GetBoundsPath(string topic, int partition)
        {
            var key = $"{CrossPlatformPath.SanitizeName(topic)}__{partition}";
            return Path.Combine(_boundsDir, key + ".json");
        }

        private static void AtomicWrite<T>(string path, T doc)
        {
            var tmp = path + ".tmp";
            var json = JsonSerializer.Serialize(doc, s_json);
            File.WriteAllText(tmp, json);
            File.Move(tmp, path, overwrite: true);
        }

        // ── Inner documents ───────────────────────────────────────────────────

        private sealed class OffsetDoc
        {
            public long CurrentOffset { get; set; }
        }

        private sealed class BoundsDoc
        {
            public long MinOffset { get; set; }
            public long MaxOffset { get; set; }
        }
    }
}
