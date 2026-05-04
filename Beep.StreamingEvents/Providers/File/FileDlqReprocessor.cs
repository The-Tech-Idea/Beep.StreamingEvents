using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-based <see cref="IDlqReprocessor"/> that reads from the <c>dead_letters</c> directory
    /// (shared with <see cref="FileDeadLetterWriter"/>).
    /// </summary>
    public sealed class FileDlqReprocessor : IDlqReprocessor
    {
        private readonly string _dataDir;
        private readonly string _dir;
        private readonly long _maxSegmentBytes;
        private readonly int _indexIntervalBytes;
        private readonly ILogger<FileDlqReprocessor>? _logger;
        private IBrokerAdapter? _replayBroker;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FileDlqReprocessor(BeepStreamConfigFile config, ILogger<FileDlqReprocessor>? logger = null)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dataDir = root;
            _dir = Path.Combine(root, "dead_letters");
            _maxSegmentBytes = config?.GetLong("storage.file.segment.max.bytes", 1_073_741_824) ?? 1_073_741_824;
            _indexIntervalBytes = config?.GetInt("storage.file.index.interval", 4096) ?? 4096;
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        internal void BindReplayBroker(IBrokerAdapter broker)
        {
            _replayBroker = broker ?? throw new ArgumentNullException(nameof(broker));
        }

        public FileDlqReprocessor(string dataDir, ILogger<FileDlqReprocessor>? logger = null)
        {
            _dataDir = dataDir ?? throw new ArgumentNullException(nameof(dataDir));
            _dir = Path.Combine(_dataDir, "dead_letters");
            _maxSegmentBytes = 1_073_741_824;
            _indexIntervalBytes = 4096;
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        public async Task<DlqReprocessResult> ReprocessAsync(DlqReprocessRequest request, CancellationToken cancellationToken = default)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));

            var candidates = LoadQuarantined(request.DlqTopicName, cancellationToken)
                .Take(request.MaxMessages)
                .ToList();

            var skipped = 0;
            if (request.Filter is not null)
            {
                var filtered = candidates.Where(e => request.Filter(e.Envelope)).ToList();
                skipped = candidates.Count - filtered.Count;
                candidates = filtered;
            }

            if (request.Mode == DlqReprocessMode.DryRun)
            {
                var dryMessages = candidates
                    .Select(e => $"Would reprocess: {e.Envelope.OriginalEventId} from {e.Envelope.OriginalTopic} to {ResolveTargetTopic(request, e.Doc)}")
                    .ToList();
                return new DlqReprocessResult
                {
                    Reprocessed = 0,
                    Skipped = skipped,
                    Failed = 0,
                    DryRunMessages = dryMessages
                };
            }

            int reprocessed = 0;
            int failed = 0;

            var broker = _replayBroker;
            FileBasedStorageProvider? ownedStorage = null;
            StorageBackedBrokerAdapter? ownedBroker = null;

            if (broker is null)
            {
                ownedStorage = new FileBasedStorageProvider(_dataDir, _maxSegmentBytes, _indexIntervalBytes);
                await ownedStorage.InitializeAsync(cancellationToken).ConfigureAwait(false);

                ownedBroker = new StorageBackedBrokerAdapter(ownedStorage);
                await ownedBroker.ConnectAsync(cancellationToken).ConfigureAwait(false);
                broker = ownedBroker;
            }

            try
            {
                foreach (var candidate in candidates)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var targetTopic = ResolveTargetTopic(request, candidate.Doc);
                    if (string.IsNullOrWhiteSpace(targetTopic))
                    {
                        failed++;
                        _logger?.LogWarning(
                            "DLQ reprocessor could not determine a replay target for dead-letter event {OriginalEventId} from {DlqTopic}.",
                            candidate.Doc.OriginalEventId,
                            request.DlqTopicName);
                        continue;
                    }

                    if (!TryBuildPublishRequest(candidate.Doc, targetTopic, request.ResetRetryCount, out var publishRequest))
                    {
                        failed++;
                        continue;
                    }

                    var result = await broker.PublishAsync(publishRequest, cancellationToken).ConfigureAwait(false);
                    if (!result.Success)
                    {
                        failed++;
                        _logger?.LogWarning(
                            "DLQ reprocessor failed to republish dead-letter event {OriginalEventId} to {TargetTopic}: {Reason}",
                            candidate.Doc.OriginalEventId,
                            targetTopic,
                            result.FailureReason);
                        continue;
                    }

                    await UpdateStatusAsync(candidate.Path, "Replayed", cancellationToken).ConfigureAwait(false);
                    reprocessed++;
                }
            }
            finally
            {
                if (ownedBroker is not null)
                    await ownedBroker.DisconnectAsync(cancellationToken).ConfigureAwait(false);

                if (ownedStorage is not null)
                    await ownedStorage.DisposeAsync().ConfigureAwait(false);
            }

            return new DlqReprocessResult
            {
                Reprocessed = reprocessed,
                Skipped = skipped,
                Failed = failed
            };
        }

        public async IAsyncEnumerable<DlqEnvelope<object>> PeekAsync(
            string dlqTopic,
            int maxMessages = 50,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            int count = 0;
            foreach (var (_, _, envelope) in LoadQuarantined(dlqTopic, cancellationToken))
            {
                if (count >= maxMessages) yield break;
                yield return envelope;
                count++;
            }
            await Task.CompletedTask;
        }

        public Task<int> PurgeAsync(string dlqTopic, Func<DlqEnvelope<object>, bool>? filter = null, CancellationToken cancellationToken = default)
        {
            int removed = 0;
            foreach (var (path, _, envelope) in LoadQuarantined(dlqTopic, cancellationToken))
            {
                if (filter is null || filter(envelope))
                {
                    File.Delete(path);
                    removed++;
                }
            }
            return Task.FromResult(removed);
        }

        public Task<long> GetDlqDepthAsync(string dlqTopic, CancellationToken cancellationToken = default)
        {
            long count = LoadQuarantined(dlqTopic, cancellationToken).Count();
            return Task.FromResult(count);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private IEnumerable<(string Path, DeadLetterDoc Doc, DlqEnvelope<object> Envelope)> LoadQuarantined(string dlqTopic, CancellationToken ct)
        {
            if (!Directory.Exists(_dir)) yield break;

            foreach (var file in Directory.EnumerateFiles(_dir, "*.json"))
            {
                ct.ThrowIfCancellationRequested();
                DeadLetterDoc doc = null;
                try { doc = FileJsonDocumentStore.Read<DeadLetterDoc>(file, s_json, ct); }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "File DLQ reprocessor skipped corrupt dead-letter file {FilePath}.",
                        file);
                    continue;
                }

                if (doc is null || doc.Status != "Quarantined") continue;
                if (!string.Equals(doc.DeadLetterTopic, dlqTopic, StringComparison.Ordinal)) continue;

                yield return (file, doc, BuildEnvelope(doc));
            }
        }

        private string ResolveTargetTopic(DlqReprocessRequest request, DeadLetterDoc doc)
            => request.Mode == DlqReprocessMode.SendToAlternateTopic
                ? request.TargetTopicName ?? string.Empty
                : doc.OriginalTopic ?? string.Empty;

        private bool TryBuildPublishRequest(
            DeadLetterDoc doc,
            string targetTopic,
            bool resetRetryCount,
            out BrokerPublishRequest publishRequest)
        {
            publishRequest = null!;

            if (!TryDecodePayload(doc, out var payloadBytes))
                return false;

            var headers = ParseHeaders(doc);
            if (resetRetryCount)
                headers[StreamHeaderNames.RetryCount] = "0";

            headers.Remove(StreamHeaderNames.DeadLetterReason);
            headers.Remove(StreamHeaderNames.FailureReason);
            headers.Remove(StreamHeaderNames.OriginalTopic);
            headers.Remove(StreamHeaderNames.OriginalOffset);
            headers.Remove(StreamHeaderNames.RetryLevel);
            headers.Remove(StreamHeaderNames.RetryAfterMs);
            headers.Remove(StreamHeaderNames.IdempotencyKey);

            var originalEventId = string.IsNullOrWhiteSpace(doc.OriginalEventId)
                ? Guid.NewGuid().ToString("N")
                : doc.OriginalEventId;
            var replayEventId = Guid.NewGuid().ToString("N");
            headers[StreamHeaderNames.CausationId] = originalEventId;

            var eventId = replayEventId;
            var idempotencyKey = replayEventId;
            var contentType = headers.TryGetValue(StreamHeaderNames.ContentType, out var headerContentType)
                && !string.IsNullOrWhiteSpace(headerContentType)
                    ? headerContentType
                    : "application/json";

            publishRequest = new BrokerPublishRequest
            {
                Topic = targetTopic,
                EventId = eventId,
                IdempotencyKey = idempotencyKey,
                PartitionKey = string.Empty,
                PayloadBytes = payloadBytes,
                ContentType = contentType,
                Headers = headers
            };

            return true;
        }

        private bool TryDecodePayload(DeadLetterDoc doc, out byte[] payloadBytes)
        {
            payloadBytes = Array.Empty<byte>();
            if (string.IsNullOrWhiteSpace(doc.OriginalPayloadBase64))
            {
                _logger?.LogWarning(
                    "DLQ reprocessor could not republish dead-letter event {OriginalEventId} because no payload was stored.",
                    doc.OriginalEventId);
                return false;
            }

            try
            {
                payloadBytes = Convert.FromBase64String(doc.OriginalPayloadBase64);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "DLQ reprocessor found invalid payload encoding for dead-letter event {OriginalEventId} on topic {DeadLetterTopic}; replay skipped.",
                    doc.OriginalEventId,
                    doc.DeadLetterTopic);
                return false;
            }
        }

        private Dictionary<string, string> ParseHeaders(DeadLetterDoc doc)
        {
            if (string.IsNullOrWhiteSpace(doc.OriginalHeadersJson))
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                return JsonSerializer.Deserialize<Dictionary<string, string>>(doc.OriginalHeadersJson)
                    ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "DLQ reprocessor found invalid headers for dead-letter event {OriginalEventId} on topic {DeadLetterTopic}; replay continues with empty headers.",
                    doc.OriginalEventId,
                    doc.DeadLetterTopic);
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        private DlqEnvelope<object> BuildEnvelope(DeadLetterDoc doc)
        {
            object payload = null;
            if (!string.IsNullOrEmpty(doc.OriginalPayloadBase64))
            {
                try
                {
                    var bytes = Convert.FromBase64String(doc.OriginalPayloadBase64);
                    try { payload = JsonSerializer.Deserialize<object>(bytes); }
                    catch { payload = bytes; }
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "File DLQ reprocessor found invalid payload encoding for dead-letter event {OriginalEventId} on topic {DeadLetterTopic}; preserving raw payload text.",
                        doc.OriginalEventId,
                        doc.DeadLetterTopic);
                    payload = doc.OriginalPayloadBase64;
                }
            }

            Dictionary<string, string> headers = null;
            if (!string.IsNullOrEmpty(doc.OriginalHeadersJson))
            {
                try { headers = JsonSerializer.Deserialize<Dictionary<string, string>>(doc.OriginalHeadersJson); }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "File DLQ reprocessor found invalid headers for dead-letter event {OriginalEventId} on topic {DeadLetterTopic}; continuing with empty headers.",
                        doc.OriginalEventId,
                        doc.DeadLetterTopic);
                    headers = new Dictionary<string, string>();
                }
            }

            return new DlqEnvelope<object>
            {
                OriginalEventId = doc.OriginalEventId ?? string.Empty,
                OriginalTopic = doc.OriginalTopic ?? string.Empty,
                FailureReason = doc.FailureReason ?? string.Empty,
                RetryCount = doc.AttemptCount,
                LastFailureAt = new DateTimeOffset(doc.DeadLetteredAt, TimeSpan.Zero),
                OriginalPayload = payload,
                OriginalHeaders = headers ?? new Dictionary<string, string>()
            };
        }

        private static async Task UpdateStatusAsync(string path, string status, CancellationToken ct)
        {
            var doc = await FileJsonDocumentStore.ReadAsync<DeadLetterDoc>(path, s_json, ct).ConfigureAwait(false);
            if (doc is null) return;
            doc.Status = status;
            await FileJsonDocumentStore.WriteAtomicAsync(path, doc, s_json, ct).ConfigureAwait(false);
        }

    }
}
