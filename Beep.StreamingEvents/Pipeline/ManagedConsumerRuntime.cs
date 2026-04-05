using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Managed consumer runtime that dispatches broker messages to a worker pool.
    /// </summary>
    /// <remarks>
    /// <para><b>R3-P5-01 P-18 — auto-commit semantics:</b> The consume loop uses
    /// <c>autoCommit: true</c>. Handler failures lose the message (no re-delivery).
    /// If at-least-once semantics are required, disable auto-commit and add explicit
    /// <c>AckAsync</c> calls.</para>
    /// <para><b>R3-P5-01 P-10 — deserialization DLQ:</b> Deserialization failures in
    /// <c>ConsumeLoopAsync</c> are silently dropped (no DLQ routing). If DLQ routing
    /// for deserialization failures is required, it must be added explicitly.</para>
    /// </remarks>
    internal sealed class ManagedConsumerRuntime<T> : IDisposable
    {
        private readonly IBrokerAdapter _broker;
        private readonly IEventSerializer _serializer;
        private readonly string _topic;
        private readonly string _consumerGroup;

        private readonly ConsumerWorkerPool<T> _workerPool;
        private readonly BackpressureController _backpressure;
        private readonly RetryTopicRouter _retryRouter;

        private CancellationTokenSource _cts;
        private Task _consumeTask;
        private bool _disposed;
        private int _dispatchedCount;

        internal ManagedConsumerRuntime(
            IBrokerAdapter broker,
            IEventSerializer serializer,
            string topic,
            string consumerGroup,
            Func<ReceivedEvent<T>, CancellationToken, Task> handler,
            int concurrency,
            int queueCapacity,
            BackpressureController backpressure,
            RetryTopicRouter retryRouter)
        {
            ArgumentNullException.ThrowIfNull(broker);
            ArgumentNullException.ThrowIfNull(serializer);
            ArgumentNullException.ThrowIfNull(topic);
            ArgumentNullException.ThrowIfNull(consumerGroup);
            ArgumentNullException.ThrowIfNull(handler);

            _broker = broker;
            _serializer = serializer;
            _topic = topic;
            _consumerGroup = consumerGroup;
            _backpressure = backpressure;
            _retryRouter = retryRouter;

            _workerPool = new ConsumerWorkerPool<T>(
                handler: async (evt, ct) =>
                {
                    try
                    {
                        await handler(evt, ct).ConfigureAwait(false);
                        _backpressure?.OnDequeue(Interlocked.Decrement(ref _dispatchedCount));
                    }
                    catch (Exception ex)
                    {
                        _backpressure?.OnDequeue(Interlocked.Decrement(ref _dispatchedCount));

                        if (_retryRouter != null)
                        {
                            try
                            {
                                await _retryRouter.RouteFailureAsync(
                                    evt.Envelope,
                                    CreateRetryMessage(evt),
                                    ex,
                                    currentAttempt: 0,
                                    ct).ConfigureAwait(false);
                            }
                            catch
                            {
                                // Best-effort retry routing.
                            }
                        }
                    }
                },
                concurrency: concurrency,
                queueCapacity: queueCapacity);
        }

        public void Start()
        {
            if (_consumeTask != null) return;

            _cts = new CancellationTokenSource();
            _workerPool.Start();
            _consumeTask = ConsumeLoopAsync(_cts.Token);
        }

        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            _cts?.Cancel();
            await _workerPool.StopAsync(cancellationToken).ConfigureAwait(false);

            if (_consumeTask != null)
            {
                try { await _consumeTask.WaitAsync(cancellationToken).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _cts?.Cancel();
            _cts?.Dispose();
            _workerPool.Dispose();
        }

        private async Task ConsumeLoopAsync(CancellationToken cancellationToken)
        {
            var request = StreamConsumePrimitives.CreateSubscribeRequest(
                _topic,
                _consumerGroup,
                autoCommit: true,
                maxConcurrency: 1);

            try
            {
                await foreach (var brokerMsg in _broker.SubscribeAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    if (cancellationToken.IsCancellationRequested) break;

                    if (_backpressure != null)
                    {
                        await _backpressure.WaitIfPressuredAsync(cancellationToken).ConfigureAwait(false);
                        _backpressure.OnEnqueue(Interlocked.Increment(ref _dispatchedCount));
                    }
                    else
                    {
                        Interlocked.Increment(ref _dispatchedCount);
                    }

                    EventEnvelope<T> envelope;
                    try
                    {
                        envelope = StreamEnvelopeFactory.Deserialize<T>(
                            brokerMsg,
                            _serializer,
                            fallbackEventType: brokerMsg.ContentType);
                    }
                    catch
                    {
                        Interlocked.Decrement(ref _dispatchedCount);
                        continue;
                    }

                    var receivedEvent = StreamConsumePrimitives.CreateReceivedEvent(
                        envelope,
                        NoOpAckContext.Instance,
                        _topic,
                        brokerMsg.Partition,
                        brokerMsg.Offset);

                    await _workerPool.DispatchAsync(receivedEvent, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Expected on shutdown.
            }
        }

        private BrokerMessage CreateRetryMessage(ReceivedEvent<T> evt)
        {
            return new BrokerMessage
            {
                Topic = _topic,
                Partition = evt.Partition?.PartitionId ?? 0,
                Offset = evt.Partition?.Offset ?? 0,
                EventId = evt.Envelope?.EventId,
                PayloadBytes = evt.Envelope != null
                    ? _serializer.Serialize(evt.Envelope.Payload).ToArray()
                    : null,
                ContentType = evt.Envelope?.EventType
            };
        }
    }
}