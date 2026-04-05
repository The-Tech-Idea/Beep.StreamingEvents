using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Hosted-service-style outbox dispatcher.
    /// Drains <see cref="IOutboxStore"/> pending records and forwards them to the broker.
    /// Uses an in-process <see cref="ChannelBasedDispatchQueue{T}"/> as the dispatch pipeline.
    /// </summary>
    public sealed class OutboxDispatcherService : IDisposable
    {
        private readonly IOutboxStore _store;
        private readonly IBrokerAdapter _broker;
        private readonly IEventSerializer _serializer;
        private readonly ChannelBasedDispatchQueue<OutboxRecord> _queue;

        private readonly int _batchSize;
        private readonly TimeSpan _pollInterval;

        private CancellationTokenSource _cts;
        private Task _pollerTask;
        private Task _dispatchTask;
        private bool _disposed;

        public OutboxDispatcherService(
            IOutboxStore store,
            IBrokerAdapter broker,
            IEventSerializer serializer,
            int batchSize = 50,
            int channelCapacity = 512,
            TimeSpan? pollInterval = null)
        {
            _store      = store ?? throw new ArgumentNullException(nameof(store));
            _broker     = broker ?? throw new ArgumentNullException(nameof(broker));
            _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
            _batchSize  = batchSize;
            _pollInterval = pollInterval ?? TimeSpan.FromSeconds(5);
            _queue = new ChannelBasedDispatchQueue<OutboxRecord>(channelCapacity);
        }

        // ── Start / Stop ────────────────────────────────────────────────────────

        public void Start(CancellationToken hostCancellationToken = default)
        {
            _cts = CancellationTokenSource.CreateLinkedTokenSource(hostCancellationToken);
            _pollerTask  = Task.Run(() => PollLoopAsync(_cts.Token), _cts.Token);
            _dispatchTask = Task.Run(() => DispatchLoopAsync(_cts.Token), _cts.Token);
        }

        public async Task StopAsync()
        {
            _cts.Cancel();
            _queue.Complete();

            try { await Task.WhenAll(_pollerTask, _dispatchTask).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }

        // ── Poller: DB → Channel ────────────────────────────────────────────────

        private async Task PollLoopAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    var pending = await _store.FetchPendingAsync(_batchSize, cancellationToken)
                        .ConfigureAwait(false);

                    foreach (var record in pending)
                        await _queue.EnqueueAsync(record, cancellationToken).ConfigureAwait(false);

                    if (pending.Count == 0)
                        await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception) { await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false); }
            }
        }

        // ── Dispatcher: Channel → Broker ────────────────────────────────────────

        private async Task DispatchLoopAsync(CancellationToken cancellationToken)
        {
            await foreach (var record in _queue.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                try
                {
                    var request = new BrokerPublishRequest
                    {
                        Topic          = record.Topic,
                        EventId        = record.EventId,
                        IdempotencyKey = record.IdempotencyKey,
                        PartitionKey   = record.PartitionKey,
                        PayloadBytes   = record.PayloadBytes,
                        ContentType    = record.ContentType,
                        Headers = new System.Collections.Generic.Dictionary<string, string>
                        {
                            ["event-type"]     = record.EventType ?? string.Empty,
                            ["correlation-id"] = record.CorrelationId ?? string.Empty,
                            ["outbox-id"]      = record.OutboxId
                        }
                    };

                    var result = await _broker.PublishAsync(request, cancellationToken).ConfigureAwait(false);

                    if (result.Success)
                        await _store.MarkDispatchedAsync(record.OutboxId, cancellationToken).ConfigureAwait(false);
                    else
                        await _store.MarkFailedAsync(record.OutboxId, result.FailureReason, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    await _store.MarkFailedAsync(record.OutboxId, ex.Message, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        // ── IDisposable ─────────────────────────────────────────────────────────

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _cts?.Cancel();
            _queue.Dispose();
            _cts?.Dispose();
        }
    }
}
