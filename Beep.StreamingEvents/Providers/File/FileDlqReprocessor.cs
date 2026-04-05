using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-based <see cref="IDlqReprocessor"/> that reads from the <c>dead_letters</c> directory
    /// (shared with <see cref="FileDeadLetterWriter"/>).
    /// </summary>
    public sealed class FileDlqReprocessor : IDlqReprocessor
    {
        private readonly string _dir;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FileDlqReprocessor(BeepStreamConfigFile config)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "dead_letters");
            Directory.CreateDirectory(_dir);
        }

        public FileDlqReprocessor(string dataDir)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "dead_letters");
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
                try { doc = JsonSerializer.Deserialize<DeadLetterDoc>(File.ReadAllText(file), s_json); }
                catch { continue; }

                if (doc is null || doc.Status != "Quarantined") continue;
                if (!string.Equals(doc.DeadLetterTopic, dlqTopic, StringComparison.Ordinal)) continue;

                yield return (file, BuildEnvelope(doc));
            }
        }

        private static DlqEnvelope<object> BuildEnvelope(DeadLetterDoc doc)
        {
            object payload = null;
            if (!string.IsNullOrEmpty(doc.OriginalPayloadBase64))
            {
                var bytes = Convert.FromBase64String(doc.OriginalPayloadBase64);
                try { payload = JsonSerializer.Deserialize<object>(bytes); }
                catch { payload = bytes; }
            }

            Dictionary<string, string> headers = null;
            if (!string.IsNullOrEmpty(doc.OriginalHeadersJson))
            {
                try { headers = JsonSerializer.Deserialize<Dictionary<string, string>>(doc.OriginalHeadersJson); }
                catch { headers = new Dictionary<string, string>(); }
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
            var bytes = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
            var doc = JsonSerializer.Deserialize<DeadLetterDoc>(bytes, s_json);
            if (doc is null) return;
            doc.Status = status;
            var tmp = path + ".tmp";
            var outBytes = JsonSerializer.SerializeToUtf8Bytes(doc, s_json);
            await File.WriteAllBytesAsync(tmp, outBytes, ct).ConfigureAwait(false);
            File.Move(tmp, path, overwrite: true);
        }

        private sealed class DeadLetterDoc
        {
            public string DeadLetterId { get; set; }
            public string OriginalEventId { get; set; }
            public string OriginalTopic { get; set; }
            public string DeadLetterTopic { get; set; }
            public string ConsumerGroup { get; set; }
            public string FailureReason { get; set; }
            public string FailureCategory { get; set; }
            public int AttemptCount { get; set; }
            public DateTime FirstFailedAt { get; set; }
            public DateTime DeadLetteredAt { get; set; }
            public string OriginalPayloadBase64 { get; set; }
            public string OriginalHeadersJson { get; set; }
            public string Status { get; set; }
        }
    }
}
