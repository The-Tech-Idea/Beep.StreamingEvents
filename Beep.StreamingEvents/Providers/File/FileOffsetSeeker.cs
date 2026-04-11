using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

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
        private readonly ILogger<FileOffsetSeeker>? _logger;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FileOffsetSeeker(BeepStreamConfigFile config, ILogger<FileOffsetSeeker>? logger = null)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _offsetDir = Path.Combine(root, "offsets");
            _boundsDir = Path.Combine(root, "offset_bounds");
            _logger = logger;
            Directory.CreateDirectory(_offsetDir);
            Directory.CreateDirectory(_boundsDir);
        }

        public FileOffsetSeeker(string dataDir, ILogger<FileOffsetSeeker>? logger = null)
        {
            _offsetDir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "offsets");
            _boundsDir = Path.Combine(dataDir, "offset_bounds");
            _logger = logger;
            Directory.CreateDirectory(_offsetDir);
            Directory.CreateDirectory(_boundsDir);
        }

        // ── IOffsetSeeker ─────────────────────────────────────────────────────

        public Task SeekAsync(SeekRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            foreach (var partition in request.Partitions)
            {
                cancellationToken.ThrowIfCancellationRequested();

                long targetOffset = request.Target switch
                {
                    OffsetResetTarget.Earliest => GetMinOffset(request.Topic, partition, cancellationToken),
                    OffsetResetTarget.Latest => GetMaxOffset(request.Topic, partition, cancellationToken),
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
                cancellationToken.ThrowIfCancellationRequested();

                var previous = ReadOffset(request.Topic, request.ConsumerGroup, partition, cancellationToken);
                var target = GetMinOffset(request.Topic, partition, cancellationToken);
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
                cancellationToken.ThrowIfCancellationRequested();

                var min = GetMinOffset(topic, partition, cancellationToken);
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
                cancellationToken.ThrowIfCancellationRequested();

                var previous = ReadOffset(topic, string.Empty, partition, cancellationToken);
                var max = GetMaxOffset(topic, partition, cancellationToken);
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

        private long ReadOffset(string topic, string consumerGroup, int partition, CancellationToken cancellationToken)
        {
            var path = GetOffsetPath(topic, consumerGroup, partition);
            if (!File.Exists(path)) return 0;

            var doc = TryRead<OffsetDoc>(path, cancellationToken, "read committed offset");
            return doc?.CurrentOffset ?? 0;
        }

        private long GetMinOffset(string topic, int partition, CancellationToken cancellationToken)
        {
            var path = GetBoundsPath(topic, partition);
            if (!File.Exists(path)) return 0;

            var doc = TryRead<BoundsDoc>(path, cancellationToken, "read minimum offset bound");
            return doc?.MinOffset ?? 0;
        }

        private long GetMaxOffset(string topic, int partition, CancellationToken cancellationToken)
        {
            var path = GetBoundsPath(topic, partition);
            if (!File.Exists(path)) return 0;

            var doc = TryRead<BoundsDoc>(path, cancellationToken, "read maximum offset bound");
            return doc?.MaxOffset ?? 0;
        }

        private TDoc? TryRead<TDoc>(
            string path,
            CancellationToken cancellationToken,
            string operation)
        {
            try
            {
                return FileJsonDocumentStore.Read<TDoc>(path, s_json, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "File offset seeker {Operation} skipped corrupt persisted document at {Path}",
                    operation,
                    path);
                return default;
            }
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
            => FileJsonDocumentStore.WriteAtomic(path, doc, s_json);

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
