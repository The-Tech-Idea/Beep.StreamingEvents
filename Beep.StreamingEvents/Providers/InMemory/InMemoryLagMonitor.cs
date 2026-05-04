using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// In-memory <see cref="IConsumerLagMonitor"/> implementation backed by
    /// <see cref="InMemoryBrokerAdapter"/>.
    /// <para>
    /// Lag is estimated from two counters maintained by this class:
    /// <list type="bullet">
    ///   <item>
    ///     <term>High-water mark</term>
    ///     <description>
    ///       Incremented by subscribing to <see cref="InMemoryBrokerAdapter.MessagePublished"/>
    ///       — one increment per topic per publish call.
    ///     </description>
    ///   </item>
    ///   <item>
    ///     <term>Committed offset</term>
    ///     <description>
    ///       Incremented when the coordinator calls <see cref="RecordConsumed"/> after a
    ///       consumer handler completes successfully.
    ///     </description>
    ///   </item>
    /// </list>
    /// This gives a best-effort "number of messages not yet processed" view suitable for
    /// observability and testing. Replace with a broker-native implementation (Kafka
    /// AdminClient, etc.) for production use.
    /// </para>
    /// Thread-safe.
    /// </summary>
    public sealed class InMemoryLagMonitor : IConsumerLagMonitor, IDisposable
    {
        // ── Registration ──────────────────────────────────────────────────────

        // Key: (topic, consumerGroup). Value: unit (we only need set membership)
        private readonly ConcurrentDictionary<(string Topic, string Group), byte> _registered =
            new();

        // ── HWM tracking ──────────────────────────────────────────────────────

        // Key: topic. Value: total messages published.
        private readonly ConcurrentDictionary<string, long> _published =
            new(StringComparer.OrdinalIgnoreCase);

        // ── Consumed tracking ─────────────────────────────────────────────────

        // Key: (topic, consumerGroup). Value: total messages successfully consumed.
        private readonly ConcurrentDictionary<(string Topic, string Group), long> _consumed =
            new();

        // ── Previous lag (for trend computation) ─────────────────────────────

        // Key: (topic, consumerGroup, partition=0). Value: previous lag sample.
        private readonly ConcurrentDictionary<(string Topic, string Group), long> _prevLag =
            new();

        private readonly InMemoryBrokerAdapter _broker;
        private bool _disposed;

        // ── Construction ─────────────────────────────────────────────────────

        public InMemoryLagMonitor(InMemoryBrokerAdapter broker)
        {
            _broker = broker ?? throw new ArgumentNullException(nameof(broker));
            _broker.MessagePublished += OnMessagePublished;
        }

        // ── IConsumerLagMonitor ───────────────────────────────────────────────

        /// <inheritdoc/>
        public void RegisterGroup(string topic, string consumerGroup)
        {
            ArgumentNullException.ThrowIfNull(topic);
            ArgumentNullException.ThrowIfNull(consumerGroup);
            _registered.TryAdd((topic, consumerGroup), 0);
        }

        /// <inheritdoc/>
        public void UnregisterGroup(string topic, string consumerGroup)
        {
            _registered.TryRemove((topic, consumerGroup), out _);
            _consumed.TryRemove((topic, consumerGroup), out _);
            _prevLag.TryRemove((topic, consumerGroup), out _);
        }

        /// <inheritdoc/>
        public Task<ConsumerGroupLagReport> GetLagAsync(
            string topic,
            string consumerGroup,
            CancellationToken cancellationToken = default)
        {
            var snapshot = BuildSnapshot(topic, consumerGroup);
            var report = new ConsumerGroupLagReport
            {
                ConsumerGroup = consumerGroup,
                SampledAt     = DateTimeOffset.UtcNow,
                Snapshots     = new[] { snapshot }
            };
            return Task.FromResult(report);
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<ConsumerGroupLagReport>> GetAllLagsAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<ConsumerGroupLagReport>>(GetAllLags());
        }

        /// <summary>
        /// Synchronous version of <see cref="GetAllLagsAsync"/>.
        /// Safe to call from sync contexts (Timer callbacks, OTel observers).
        /// </summary>
        public IReadOnlyList<ConsumerGroupLagReport> GetAllLags()
        {
            // Group registered pairs by consumerGroup so each group gets one report
            var byGroup = new Dictionary<string, List<LagSnapshot>>(StringComparer.Ordinal);

            foreach (var key in _registered.Keys)
            {
                var snap = BuildSnapshot(key.Topic, key.Group);
                if (!byGroup.TryGetValue(key.Group, out var list))
                {
                    list = new List<LagSnapshot>();
                    byGroup[key.Group] = list;
                }
                list.Add(snap);
            }

            var reports = new List<ConsumerGroupLagReport>(byGroup.Count);
            foreach (var kv in byGroup)
            {
                reports.Add(new ConsumerGroupLagReport
                {
                    ConsumerGroup = kv.Key,
                    SampledAt     = DateTimeOffset.UtcNow,
                    Snapshots     = kv.Value.AsReadOnly()
                });
            }

            return reports;
        }

        /// <inheritdoc/>
        public async IAsyncEnumerable<ConsumerGroupLagReport> PollAsync(
            TimeSpan interval,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var reports = await GetAllLagsAsync(cancellationToken).ConfigureAwait(false);
                foreach (var report in reports)
                    yield return report;

                await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
            }
        }

        // ── Public helper ─────────────────────────────────────────────────────

        /// <summary>
        /// Records that one message has been successfully consumed by <paramref name="consumerGroup"/>
        /// on <paramref name="topic"/>.  Call this from the coordinator after a handler returns
        /// <see cref="ProcessingResult.Success"/> (or equivalent committed state).
        /// </summary>
        public void RecordConsumed(string topic, string consumerGroup)
        {
            _consumed.AddOrUpdate((topic, consumerGroup), 1L, (_, prev) => prev + 1L);
        }

        // ── Internal ─────────────────────────────────────────────────────────

        private LagSnapshot BuildSnapshot(string topic, string consumerGroup)
        {
            var hwm       = _published.GetOrAdd(topic.ToUpperInvariant() /* normalise */, _ => 0L);
            // Lookup must be case-insensitive for topic but group is exact
            // Use the raw key as stored:
            hwm = _published.TryGetValue(topic, out var h) ? h : 0L;

            var committed = _consumed.TryGetValue((topic, consumerGroup), out var c) ? c : 0L;
            var lag       = Math.Max(0L, hwm - committed);

            var trend     = LagTrend.Unknown;
            long? prevLag = null;

            if (_prevLag.TryGetValue((topic, consumerGroup), out var prev))
            {
                prevLag = prev;
                trend = lag > prev ? LagTrend.Growing
                      : lag < prev ? LagTrend.Shrinking
                      : LagTrend.Stable;
            }

            // Update previous lag
            _prevLag[(topic, consumerGroup)] = lag;

            return new LagSnapshot
            {
                Topic           = topic,
                Partition       = 0,          // in-memory broker is single-partition
                ConsumerGroup   = consumerGroup,
                CommittedOffset = committed,
                HighWatermark   = hwm,
                Trend           = trend,
                PreviousLag     = prevLag,
                SampledAt       = DateTimeOffset.UtcNow
            };
        }

        private void OnMessagePublished(object? sender, BrokerMessage msg)
        {
            _published.AddOrUpdate(
                msg.Topic,
                1L,
                (_, prev) => prev + 1L);
        }

        // ── IDisposable ───────────────────────────────────────────────────────

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _broker.MessagePublished -= OnMessagePublished;
        }
    }
}
