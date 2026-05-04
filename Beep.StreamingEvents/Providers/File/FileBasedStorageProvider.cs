using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Characters invalid in file/directory names on any platform (Windows, macOS, Linux).
    /// Using a fixed set ensures consistent sanitization regardless of the current OS,
    /// so data directories are portable across platforms.
    /// </summary>
    internal static class CrossPlatformPath
    {
        internal static readonly char[] InvalidNameChars =
            Path.GetInvalidFileNameChars()
                .Union(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' })
                .ToArray();

        internal static string SanitizeName(string name) =>
            string.Join("_", name.Split(InvalidNameChars));
    }

    /// <summary>
    /// Kafka-style file-based <see cref="IStreamStorageProvider"/> that persists messages
    /// to append-only log segments with sparse offset indexes.
    /// <para>
    /// Layout:
    /// <code>
    /// {dataDir}/
    ///   {topic}/
    ///     partition-{N}/
    ///       segment-{baseOffset}.log   — append-only binary log
    ///       segment-{baseOffset}.idx   — sparse offset → file-position index
    ///     __consumer_offsets/
    ///       {consumerGroup}.json
    ///     topic-meta.json
    /// </code>
    /// </para>
    /// </summary>
    public sealed partial class FileBasedStorageProvider : IStreamStorageProvider, IHotSegmentCatalog
    {
        public string ProviderName => "File";
        public bool SupportsPersistence => true;
        internal string DataDirectory => _dataDir;

        private readonly string _dataDir;
        private readonly long _maxSegmentBytes;
        private readonly int _indexIntervalBytes;
        private readonly ILogger<FileBasedStorageProvider>? _logger;

        private readonly ConcurrentDictionary<string, TopicState> _topics = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Creates a new file-based storage provider.
        /// </summary>
        /// <param name="dataDir">Root directory for all topic data.</param>
        /// <param name="maxSegmentBytes">Maximum segment file size before rollover (default: 1 GB).</param>
        /// <param name="indexIntervalBytes">Byte interval between index entries (default: 4096).</param>
        public FileBasedStorageProvider(
            string dataDir,
            long maxSegmentBytes = 1_073_741_824,
            int indexIntervalBytes = 4096,
            ILogger<FileBasedStorageProvider>? logger = null)
        {
            _dataDir = dataDir ?? throw new ArgumentNullException(nameof(dataDir));
            _maxSegmentBytes = maxSegmentBytes;
            _indexIntervalBytes = indexIntervalBytes;
            _logger = logger;
        }

        /// <summary>
        /// Creates a provider from a <see cref="BeepStreamConfigFile"/>.
        /// </summary>
        public FileBasedStorageProvider(BeepStreamConfigFile config, ILogger<FileBasedStorageProvider>? logger = null)
        {
            _dataDir = config.GetString("storage.file.data.dir", "./data");
            _maxSegmentBytes = config.GetLong("storage.file.segment.max.bytes", 1_073_741_824);
            _indexIntervalBytes = config.GetInt("storage.file.index.interval", 4096);
            _logger = logger;
        }

        public Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            Directory.CreateDirectory(_dataDir);

            foreach (var dir in Directory.EnumerateDirectories(_dataDir))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var metaPath = Path.Combine(dir, "topic-meta.json");
                if (!File.Exists(metaPath))
                    continue;

                if (!TryReadTopicMeta(metaPath, cancellationToken, out var meta) || meta == null)
                    continue;

                var state = new TopicState(
                    dir,
                    meta.TopicName,
                    meta.PartitionCount,
                    meta.Config,
                    meta.CreatedAt,
                    _maxSegmentBytes,
                    _indexIntervalBytes,
                    _logger);
                state.RecoverPartitions();
                _topics[meta.TopicName] = state;
            }

            return Task.CompletedTask;
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var kvp in _topics)
                kvp.Value.Dispose();

            _topics.Clear();
            await Task.CompletedTask;
        }

        private TopicState GetState(string topic)
        {
            if (_topics.TryGetValue(topic, out var state))
                return state;

            throw new InvalidOperationException($"Topic '{topic}' does not exist.");
        }

        private static string SanitizeName(string name) =>
            CrossPlatformPath.SanitizeName(name);

        private bool TryReadTopicMeta(string metaPath, CancellationToken cancellationToken, out TopicMeta? meta)
        {
            try
            {
                meta = ReadJsonDocument<TopicMeta>(metaPath, cancellationToken);
                return meta != null;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "File storage provider initialize skipped corrupt topic metadata at {MetaPath}",
                    metaPath);
                meta = null;
                return false;
            }
        }

        private sealed class TopicMeta
        {
            public string TopicName { get; set; }
            public int PartitionCount { get; set; }
            public TopicStorageConfig Config { get; set; }
            public DateTime CreatedAt { get; set; }
        }
    }
}