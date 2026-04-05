using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// In-memory implementation of <see cref="IDlqReprocessor"/>.
    /// Maintains a per-topic list of dead-lettered envelopes for peek, reprocess, and purge operations.
    /// Suitable for unit tests and single-process scenarios.
    /// </summary>
    public sealed class InMemoryDlqReprocessor : IDlqReprocessor
    {
        private readonly ConcurrentDictionary<string, List<DlqEnvelope<object>>> _topics = new(StringComparer.Ordinal);
        private readonly object _lock = new();

        /// <summary>
        /// Enqueue a dead-lettered envelope into the in-memory DLQ topic.
        /// This is an infrastructure helper — not part of the <see cref="IDlqReprocessor"/> contract.
        /// </summary>
        public void Enqueue(string dlqTopic, DlqEnvelope<object> envelope)
        {
            if (envelope is null) throw new ArgumentNullException(nameof(envelope));
            var list = _topics.GetOrAdd(dlqTopic, _ => new List<DlqEnvelope<object>>());
            lock (_lock) { list.Add(envelope); }
        }

        /// <inheritdoc />
        public Task<DlqReprocessResult> ReprocessAsync(DlqReprocessRequest request, CancellationToken cancellationToken = default)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));

            if (!_topics.TryGetValue(request.DlqTopicName, out var list))
                return Task.FromResult(new DlqReprocessResult { Reprocessed = 0, Skipped = 0, Failed = 0 });

            List<DlqEnvelope<object>> candidates;
            lock (_lock)
            {
                candidates = request.Filter is not null
                    ? list.Where(request.Filter).Take(request.MaxMessages).ToList()
                    : list.Take(request.MaxMessages).ToList();
            }

            if (request.Mode == DlqReprocessMode.DryRun)
            {
                var dryMessages = candidates.Select(e => $"Would reprocess: {e.OriginalEventId} from {e.OriginalTopic}").ToList();
                return Task.FromResult(new DlqReprocessResult
                {
                    Reprocessed = 0,
                    Skipped = 0,
                    Failed = 0,
                    DryRunMessages = dryMessages
                });
            }

            int reprocessed = 0;
            lock (_lock)
            {
                foreach (var c in candidates)
                {
                    list.Remove(c);
                    reprocessed++;
                }
            }

            return Task.FromResult(new DlqReprocessResult
            {
                Reprocessed = reprocessed,
                Skipped = candidates.Count - reprocessed,
                Failed = 0
            });
        }

        /// <inheritdoc />
        public async IAsyncEnumerable<DlqEnvelope<object>> PeekAsync(
            string dlqTopic,
            int maxMessages = 50,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (!_topics.TryGetValue(dlqTopic, out var list))
                yield break;

            List<DlqEnvelope<object>> snapshot;
            lock (_lock) { snapshot = list.Take(maxMessages).ToList(); }

            foreach (var item in snapshot)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return item;
            }
            await Task.CompletedTask; // satisfy async contract
        }

        /// <inheritdoc />
        public Task<int> PurgeAsync(string dlqTopic, Func<DlqEnvelope<object>, bool>? filter = null, CancellationToken cancellationToken = default)
        {
            if (!_topics.TryGetValue(dlqTopic, out var list))
                return Task.FromResult(0);

            int removed;
            lock (_lock)
            {
                if (filter is null)
                {
                    removed = list.Count;
                    list.Clear();
                }
                else
                {
                    removed = list.RemoveAll(e => filter(e));
                }
            }
            return Task.FromResult(removed);
        }

        /// <inheritdoc />
        public Task<long> GetDlqDepthAsync(string dlqTopic, CancellationToken cancellationToken = default)
        {
            if (!_topics.TryGetValue(dlqTopic, out var list))
                return Task.FromResult(0L);

            long count;
            lock (_lock) { count = list.Count; }
            return Task.FromResult(count);
        }

        /// <summary>Removes all topics and messages (test helper).</summary>
        public void Clear() => _topics.Clear();
    }
}
