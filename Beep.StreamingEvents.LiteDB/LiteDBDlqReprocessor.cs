using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="IDlqReprocessor"/> that reads from the <c>_dead_letters</c>
    /// collection (shared with <see cref="LiteDBDeadLetterWriter"/>).
    /// </summary>
    public sealed class LiteDBDlqReprocessor : IDlqReprocessor
    {
        private const string CollectionName = "_dead_letters";
        private readonly string _connectionString;
        private LiteDatabase _db;

        public LiteDBDlqReprocessor(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                                ?? "Filename=beep_stream.db;Connection=shared";
            _db = new LiteDatabase(_connectionString);
        }

        public LiteDBDlqReprocessor(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            _db = new LiteDatabase(_connectionString);
        }

        public Task<DlqReprocessResult> ReprocessAsync(DlqReprocessRequest request, CancellationToken cancellationToken = default)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));

            var col = _db.GetCollection<BsonDocument>(CollectionName);

            var docs = col.Find(Query.And(
                    Query.EQ("DeadLetterTopic", request.DlqTopicName),
                    Query.EQ("Status", "Quarantined")))
                .Take(request.MaxMessages)
                .ToList();

            var envelopes = docs.Select(d => (Id: d["_id"].AsString, Envelope: BuildEnvelope(d))).ToList();

            var candidates = request.Filter is not null
                ? envelopes.Where(e => request.Filter(e.Envelope)).ToList()
                : envelopes;

            if (request.Mode == DlqReprocessMode.DryRun)
            {
                var dryMessages = candidates
                    .Select(e => $"Would reprocess: {e.Envelope.OriginalEventId} from {e.Envelope.OriginalTopic}")
                    .ToList();
                return Task.FromResult(new DlqReprocessResult
                {
                    Reprocessed = 0,
                    Skipped = 0,
                    Failed = 0,
                    DryRunMessages = dryMessages
                });
            }

            int reprocessed = 0;
            foreach (var (id, _) in candidates)
            {
                var doc = col.FindById(id);
                if (doc is not null)
                {
                    doc["Status"] = "Replayed";
                    col.Update(doc);
                    reprocessed++;
                }
            }

            return Task.FromResult(new DlqReprocessResult
            {
                Reprocessed = reprocessed,
                Skipped = envelopes.Count - candidates.Count,
                Failed = 0
            });
        }

        public async IAsyncEnumerable<DlqEnvelope<object>> PeekAsync(
            string dlqTopic,
            int maxMessages = 50,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<BsonDocument>(CollectionName);

            var docs = col.Find(Query.And(
                    Query.EQ("DeadLetterTopic", dlqTopic),
                    Query.EQ("Status", "Quarantined")))
                .Take(maxMessages)
                .ToList();

            foreach (var doc in docs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return BuildEnvelope(doc);
            }
            await Task.CompletedTask;
        }

        public Task<int> PurgeAsync(string dlqTopic, Func<DlqEnvelope<object>, bool>? filter = null, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<BsonDocument>(CollectionName);

            if (filter is null)
            {
                int deleted = col.DeleteMany(Query.And(
                    Query.EQ("DeadLetterTopic", dlqTopic),
                    Query.EQ("Status", "Quarantined")));
                return Task.FromResult(deleted);
            }

            var docs = col.Find(Query.And(
                    Query.EQ("DeadLetterTopic", dlqTopic),
                    Query.EQ("Status", "Quarantined")))
                .ToList();

            int removed = 0;
            foreach (var doc in docs)
            {
                var envelope = BuildEnvelope(doc);
                if (filter(envelope))
                {
                    col.Delete(doc["_id"]);
                    removed++;
                }
            }
            return Task.FromResult(removed);
        }

        public Task<long> GetDlqDepthAsync(string dlqTopic, CancellationToken cancellationToken = default)
        {
            var col = _db.GetCollection<BsonDocument>(CollectionName);
            long count = col.Count(Query.And(
                Query.EQ("DeadLetterTopic", dlqTopic),
                Query.EQ("Status", "Quarantined")));
            return Task.FromResult(count);
        }

        private static DlqEnvelope<object> BuildEnvelope(BsonDocument doc)
        {
            object payload = null;
            if (doc.ContainsKey("OriginalPayloadBytes") && doc["OriginalPayloadBytes"].IsBinary)
            {
                var bytes = doc["OriginalPayloadBytes"].AsBinary;
                try { payload = System.Text.Json.JsonSerializer.Deserialize<object>(bytes); }
                catch { payload = bytes; }
            }

            Dictionary<string, string> headers = null;
            if (doc.ContainsKey("OriginalHeadersJson") && doc["OriginalHeadersJson"].IsString)
            {
                try { headers = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(doc["OriginalHeadersJson"].AsString); }
                catch { headers = new Dictionary<string, string>(); }
            }

            return new DlqEnvelope<object>
            {
                OriginalEventId = doc.ContainsKey("OriginalEventId") ? doc["OriginalEventId"].AsString : string.Empty,
                OriginalTopic = doc.ContainsKey("OriginalTopic") ? doc["OriginalTopic"].AsString : string.Empty,
                FailureReason = doc.ContainsKey("FailureReason") ? doc["FailureReason"].AsString : string.Empty,
                RetryCount = doc.ContainsKey("AttemptCount") ? doc["AttemptCount"].AsInt32 : 0,
                LastFailureAt = doc.ContainsKey("DeadLetteredAt")
                    ? new DateTimeOffset(doc["DeadLetteredAt"].AsDateTime, TimeSpan.Zero)
                    : DateTimeOffset.MinValue,
                OriginalPayload = payload,
                OriginalHeaders = headers ?? new Dictionary<string, string>()
            };
        }
    }
}
