using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents;

internal sealed class StreamConsumerRuntime
{
    private readonly IBrokerAdapter _broker;
    private readonly IEventSerializer _serializer;
    private readonly IIdempotencyStore _idempotencyStore;
    private readonly IDeadLetterWriter _deadLetterWriter;
    private readonly StreamRuntimeSubscriptionCoordinator _runtimeSubscriptionCoordinator;
    private readonly Action<string, string, long>? _incrementCounter;

    public StreamConsumerRuntime(
        IBrokerAdapter broker,
        IEventSerializer serializer,
        IIdempotencyStore idempotencyStore,
        IDeadLetterWriter deadLetterWriter,
        StreamRuntimeSubscriptionCoordinator runtimeSubscriptionCoordinator = null,
        Action<string, string, long>? incrementCounter = null)
    {
        _broker = broker ?? throw new ArgumentNullException(nameof(broker));
        _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        _idempotencyStore = idempotencyStore;
        _deadLetterWriter = deadLetterWriter;
        _runtimeSubscriptionCoordinator = runtimeSubscriptionCoordinator;
        _incrementCounter = incrementCounter;
    }

    public async Task ConsumeAsync<TPayload>(
        SubscriptionDescriptor subscription,
        BrokerSubscribeRequest brokerRequest,
        ConsumerInterceptorChain consumerChain,
        Action onDuplicateSkipped,
        Func<ReceivedEvent<TPayload>, CancellationToken, Task<EventProcessingResult>> handler,
        StreamRetryPolicy retryPolicy,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(brokerRequest);
        ArgumentNullException.ThrowIfNull(consumerChain);
        ArgumentNullException.ThrowIfNull(onDuplicateSkipped);
        ArgumentNullException.ThrowIfNull(handler);

        retryPolicy ??= new StreamRetryPolicy();

        var lease = _runtimeSubscriptionCoordinator?.Acquire(subscription, cancellationToken);
        var runtimeToken = lease?.CancellationToken ?? cancellationToken;
        try
        {
            await foreach (var brokerMsg in _broker.SubscribeAsync(brokerRequest, runtimeToken)
                               .ConfigureAwait(false))
            {
                if (runtimeToken.IsCancellationRequested)
                    break;

                var envelope = DeserializeEnvelope<TPayload>(brokerMsg);
                if (await IsDuplicateAsync(subscription, envelope, runtimeToken).ConfigureAwait(false))
                {
                    onDuplicateSkipped();
                    _incrementCounter?.Invoke(envelope.Topic, "duplicate", 1);
                    await AckBrokerMessageAsync(brokerMsg, runtimeToken).ConfigureAwait(false);
                    continue;
                }

                var interceptorCtx = InterceptorPipelineContext.FromEnvelope(envelope);
                interceptorCtx.SetMetadata("consumerGroup", ResolveConsumerGroup(subscription));
                interceptorCtx.SetMetadata("payloadSizeBytes", (long)brokerMsg.PayloadBytes.LongLength);
                await consumerChain.RunBeforeHandleAsync(interceptorCtx, runtimeToken).ConfigureAwait(false);

                var result = await ExecuteWithRetryAsync(
                    envelope,
                    brokerMsg,
                    handler,
                    retryPolicy,
                    runtimeToken).ConfigureAwait(false);

                await consumerChain.RunAfterHandleAsync(interceptorCtx, result, runtimeToken).ConfigureAwait(false);
                RecordResultCounters(envelope.Topic, brokerMsg.PayloadBytes.LongLength, result);

                if (ShouldAck(result))
                    await AckBrokerMessageAsync(brokerMsg, runtimeToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (runtimeToken.IsCancellationRequested)
        {
            // Expected when a live runtime consumer is disconnected.
        }
        finally
        {
            lease?.Dispose();
        }
    }

    public async IAsyncEnumerable<ReceivedEvent<TPayload>> StreamAsync<TPayload>(
        SubscriptionDescriptor subscription,
        BrokerSubscribeRequest brokerRequest,
        int channelCapacity = 256,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(brokerRequest);

        var channel = Channel.CreateBounded<ReceivedEvent<TPayload>>(
            new BoundedChannelOptions(channelCapacity) { FullMode = BoundedChannelFullMode.Wait });

        _ = Task.Run(async () =>
        {
            try
            {
                await foreach (var received in SubscribeAsync<TPayload>(subscription, brokerRequest, cancellationToken)
                                   .ConfigureAwait(false))
                {
                    await channel.Writer.WriteAsync(received, cancellationToken).ConfigureAwait(false);
                }
            }
            finally
            {
                channel.Writer.TryComplete();
            }
        }, cancellationToken);

        await foreach (var item in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            yield return item;
    }

    public async IAsyncEnumerable<ReceivedEvent<TPayload>> StreamAsync<TPayload>(
        BrokerSubscribeRequest brokerRequest,
        int channelCapacity = 256,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(brokerRequest);

        var channel = Channel.CreateBounded<ReceivedEvent<TPayload>>(
            new BoundedChannelOptions(channelCapacity) { FullMode = BoundedChannelFullMode.Wait });

        _ = Task.Run(async () =>
        {
            try
            {
                await foreach (var received in SubscribeAsync<TPayload>(brokerRequest, cancellationToken)
                                   .ConfigureAwait(false))
                {
                    await channel.Writer.WriteAsync(received, cancellationToken).ConfigureAwait(false);
                }
            }
            finally
            {
                channel.Writer.TryComplete();
            }
        }, cancellationToken);

        await foreach (var item in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            yield return item;
    }

    public async IAsyncEnumerable<ReceivedEvent<TPayload>> SubscribeAsync<TPayload>(
        SubscriptionDescriptor subscription,
        BrokerSubscribeRequest brokerRequest,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(brokerRequest);

        var lease = _runtimeSubscriptionCoordinator?.Acquire(subscription, cancellationToken);
        var runtimeToken = lease?.CancellationToken ?? cancellationToken;
        try
        {
            await foreach (var brokerMsg in EnumerateSubscriptionMessagesAsync(brokerRequest, runtimeToken).ConfigureAwait(false))
            {
                if (runtimeToken.IsCancellationRequested)
                    yield break;

                yield return CreateReceivedEvent<TPayload>(brokerMsg, partitionTopic: brokerRequest.Topic);
            }
        }
        finally
        {
            lease?.Dispose();
        }
    }

    /// <summary>
    /// Subscribes to a broker topic without acquiring a runtime subscription lease.
    /// </summary>
    /// <remarks>
    /// <para><b>R3-P5-05 G-2 — UNSAFE PATH:</b> This overload bypasses
    /// <see cref="StreamRuntimeSubscriptionCoordinator"/> lifecycle management.
    /// Failover, exclusive subscription enforcement, and key-shared routing are
    /// <em>not</em> applied. Prefer the
    /// <c>SubscribeAsync(SubscriptionDescriptor, BrokerSubscribeRequest, ct)</c>
    /// overload unless the caller explicitly does not require subscription lifecycle.</para>
    /// </remarks>
    public async IAsyncEnumerable<ReceivedEvent<TPayload>> SubscribeAsync<TPayload>(
        BrokerSubscribeRequest brokerRequest,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(brokerRequest);

        await foreach (var brokerMsg in _broker.SubscribeAsync(brokerRequest, cancellationToken).ConfigureAwait(false))
        {
            if (cancellationToken.IsCancellationRequested)
                yield break;

            yield return CreateReceivedEvent<TPayload>(brokerMsg, partitionTopic: brokerRequest.Topic);
        }
    }

    private async IAsyncEnumerable<BrokerMessage> EnumerateSubscriptionMessagesAsync(
        BrokerSubscribeRequest brokerRequest,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var brokerEnumerator = _broker
            .SubscribeAsync(brokerRequest, cancellationToken)
            .GetAsyncEnumerator(cancellationToken);

        while (true)
        {
            bool hasNext;
            try
            {
                hasNext = await brokerEnumerator.MoveNextAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                yield break;
            }

            if (!hasNext)
                yield break;

            yield return brokerEnumerator.Current;
        }
    }

    private async Task<bool> IsDuplicateAsync<TPayload>(
        SubscriptionDescriptor subscription,
        EventEnvelope<TPayload> envelope,
        CancellationToken cancellationToken)
    {
        var dupPolicy = subscription.DuplicatePolicy;
        var dupEnabled = dupPolicy?.Enabled
            ?? (subscription.DeliverySemantics != DeliverySemantics.AtMostOnce);

        if (_idempotencyStore is null || !dupEnabled)
            return false;

        var window = dupPolicy?.Window ?? TimeSpan.FromHours(24);
        var preferIdempotencyKey = dupPolicy?.PreferIdempotencyKey ?? true;
        var claimKey = (preferIdempotencyKey ? envelope.IdempotencyKey : null)
            ?? envelope.EventId;

        var claimed = await _idempotencyStore
            .TryClaimAsync(claimKey, window, cancellationToken)
            .ConfigureAwait(false);

        if (claimed)
            return false;

        if ((dupPolicy?.Action ?? DuplicateEventAction.Skip) == DuplicateEventAction.Log)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[BeepStreaming] Duplicate event skipped: key={claimKey}, " +
                $"topic={subscription.TopicName}, eventId={envelope.EventId}");
        }

        return true;
    }

    private async Task<EventProcessingResult> ExecuteWithRetryAsync<TPayload>(
        EventEnvelope<TPayload> envelope,
        BrokerMessage brokerMsg,
        Func<ReceivedEvent<TPayload>, CancellationToken, Task<EventProcessingResult>> handler,
        StreamRetryPolicy policy,
        CancellationToken cancellationToken)
    {
        var received = CreateReceivedEvent(brokerMsg, envelope);

        Exception lastEx = null;
        for (var attempt = 1; attempt <= policy.MaxAttempts; attempt++)
        {
            try
            {
                var started = DateTime.UtcNow;
                var result = await handler(received, cancellationToken).ConfigureAwait(false);
                return attempt > 1
                    ? new EventProcessingResult
                    {
                        Status = EventProcessingStatus.RetriedAndSucceeded,
                        EventId = envelope.EventId,
                        Topic = envelope.Topic,
                        HandlerDuration = DateTime.UtcNow - started,
                        AttemptNumber = attempt
                    }
                    : result;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastEx = ex;
                if (attempt < policy.MaxAttempts)
                {
                    _incrementCounter?.Invoke(envelope.Topic, "retried", 1);
                    var delay = ComputeDelay(policy, attempt);
                    await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        if (_deadLetterWriter != null && policy.SendToDeadLetterOnExhaustion)
        {
            var dlq = new DeadLetterRecord
            {
                OriginalEventId = envelope.EventId,
                OriginalTopic = envelope.Topic,
                DeadLetterTopic = $"{envelope.Topic}.dlq",
                FailureReason = lastEx?.Message,
                AttemptCount = policy.MaxAttempts,
                FirstFailedAt = DateTime.UtcNow,
                OriginalPayloadBytes = brokerMsg.PayloadBytes,
                OriginalHeaders = brokerMsg.Headers
            };
            await _deadLetterWriter.WriteAsync(dlq, cancellationToken).ConfigureAwait(false);
            return EventProcessingResult.DeadLettered(envelope.EventId, envelope.Topic, lastEx?.Message);
        }

        return EventProcessingResult.Failed(envelope.EventId, envelope.Topic, lastEx?.Message, policy.MaxAttempts);
    }

    private ReceivedEvent<TPayload> CreateReceivedEvent<TPayload>(
        BrokerMessage brokerMessage,
        EventEnvelope<TPayload> envelope = null,
        string partitionTopic = null)
    {
        return StreamConsumePrimitives.CreateReceivedEvent(
            envelope ?? DeserializeEnvelope<TPayload>(brokerMessage),
            BrokerAckContext.FromMessage(_broker, brokerMessage),
            partitionTopic ?? brokerMessage.Topic,
            brokerMessage.Partition,
            brokerMessage.Offset);
    }

    private EventEnvelope<TPayload> DeserializeEnvelope<TPayload>(BrokerMessage message)
    {
        return StreamEnvelopeFactory.Deserialize<TPayload>(message, _serializer);
    }

    private static bool ShouldAck(EventProcessingResult result) =>
        result.Status == EventProcessingStatus.Succeeded
        || result.Status == EventProcessingStatus.RetriedAndSucceeded
        || result.Status == EventProcessingStatus.Skipped;

    private async Task AckBrokerMessageAsync(BrokerMessage message, CancellationToken cancellationToken)
    {
        if (message.AckHandle == null)
            return;

        await _broker.AckAsync(new BrokerAckRequest
        {
            Topic     = message.Topic,
            Partition = message.Partition,
            Offset    = message.Offset,
            AckHandle = message.AckHandle
        }, cancellationToken).ConfigureAwait(false);
    }

    private static string ResolveConsumerGroup(SubscriptionDescriptor subscription)
        => subscription.GroupPolicy?.GroupId
            ?? subscription.SubscriptionName
            ?? string.Empty;

    private void RecordResultCounters(string topic, long payloadBytes, EventProcessingResult result)
    {
        switch (result.Status)
        {
            case EventProcessingStatus.Succeeded:
            case EventProcessingStatus.RetriedAndSucceeded:
                _incrementCounter?.Invoke(topic, "consumed", 1);
                _incrementCounter?.Invoke(topic, "egress-bytes", payloadBytes);
                break;
            case EventProcessingStatus.DeadLettered:
                _incrementCounter?.Invoke(topic, "dead-lettered", 1);
                break;
            case EventProcessingStatus.Skipped:
                _incrementCounter?.Invoke(topic, "duplicate", 1);
                break;
            default:
                _incrementCounter?.Invoke(topic, "failed", 1);
                break;
        }
    }

    private static TimeSpan ComputeDelay(StreamRetryPolicy policy, int attempt) =>
        policy.BackoffMode switch
        {
            BackoffMode.Fixed => policy.BaseDelay,
            BackoffMode.Linear => policy.BaseDelay * attempt,
            BackoffMode.Jitter => policy.BaseDelay * attempt * (1 + Random.Shared.NextDouble() * 0.2),
            _ => TimeSpan.FromMilliseconds(Math.Min(
                policy.BaseDelay.TotalMilliseconds * Math.Pow(2, attempt - 1),
                policy.MaxDelay.TotalMilliseconds))
        };
}