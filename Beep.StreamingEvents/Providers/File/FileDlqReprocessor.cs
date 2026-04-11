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
        private readonly string _dir;
        private readonly ILogger<FileDlqReprocessor>? _logger;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FileDlqReprocessor(BeepStreamConfigFile config, ILogger<FileDlqReprocessor>? logger = null)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "dead_letters");
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        public FileDlqReprocessor(string dataDir, ILogger<FileDlqReprocessor>? logger = null)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "dead_letters");
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        public async Task<DlqReprocessResult> ReprocessAsync(DlqReprocessRequest request, CancellationToken cancellationToken = default)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));

            var candidates = LoadQuarantined(request.DlqTopicName, cancellationToken)
                .Take(request.MaxMessages)
                .ToList();

            if (request.Filter is not null)
                candidates = candidates.Where(e => request.Filter(e.Envelope)).ToList();

            if (request.Mode == DlqReprocessMode.DryRun)
            {
                var dryMessages = candidates
                    .Select(e => $"Would reprocess: {e.Envelope.OriginalEventId} from {e.Envelope.OriginalTopic}")
                    .ToList();
                return new DlqReprocessResult
                {
                    Reprocessed = 0,
                    Skipped = 0,
                    Failed = 0,
                    DryRunMessages = dryMessages
                };
            }

            int reprocessed = 0;
            foreach (var (path, _) in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await UpdateStatusAsync(path, "Replayed", cancellationToken).ConfigureAwait(false);
                reprocessed++;
            }

            return new DlqReprocessResult
            {
                Reprocessed = reprocessed,
                Skipped = 0,
                Failed = 0
            };
        }

        public async IAsyncEnumerable<DlqEnvelope<object>> PeekAsync(
            string dlqTopic,
            int maxMessages = 50,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            int count = 0;
            foreach (var (_, envelope) in LoadQuarantined(dlqTopic, cancellationToken))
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
            foreach (var (path, envelope) in LoadQuarantined(dlqTopic, cancellationToken))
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

        private IEnumerable<(string Path, DlqEnvelope<object> Envelope)> LoadQuarantined(string dlqTopic, CancellationToken ct)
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

                yield return (file, BuildEnvelope(doc));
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
