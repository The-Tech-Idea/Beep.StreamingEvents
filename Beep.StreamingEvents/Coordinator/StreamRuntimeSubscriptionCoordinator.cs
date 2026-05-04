using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Engine;

namespace TheTechIdea.Beep.StreamandEvents;

internal sealed class StreamRuntimeSubscriptionCoordinator
{
    private static readonly TimeSpan DefaultFailoverTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DefaultHeartbeatInterval = TimeSpan.FromSeconds(10);

    private readonly string _instanceId;
    private readonly ExclusiveSubscriptionManager _exclusiveManager;
    private readonly SharedSubscriptionDispatcher _sharedDispatcher;
    private readonly FailoverSubscriptionManager _failoverManager;
    private readonly KeySharedRouter _keySharedRouter;
    private readonly ConcurrentDictionary<string, RuntimeSubscriptionLease> _activeConsumers = new(StringComparer.Ordinal);

    private long _consumerSequence;

    public StreamRuntimeSubscriptionCoordinator(
        string instanceId,
        ExclusiveSubscriptionManager exclusiveManager,
        SharedSubscriptionDispatcher sharedDispatcher,
        FailoverSubscriptionManager failoverManager,
        KeySharedRouter keySharedRouter)
    {
        _instanceId = string.IsNullOrWhiteSpace(instanceId)
            ? throw new ArgumentException("Instance ID is required.", nameof(instanceId))
            : instanceId;
        _exclusiveManager = exclusiveManager ?? throw new ArgumentNullException(nameof(exclusiveManager));
        _sharedDispatcher = sharedDispatcher ?? throw new ArgumentNullException(nameof(sharedDispatcher));
        _failoverManager = failoverManager ?? throw new ArgumentNullException(nameof(failoverManager));
        _keySharedRouter = keySharedRouter ?? throw new ArgumentNullException(nameof(keySharedRouter));
    }

    public RuntimeSubscriptionLease Acquire(
        SubscriptionDescriptor subscription,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        if (subscription.SubscriptionType == SubscriptionType.ConsumerGroup)
            return null;

        var topic = subscription.TopicName
            ?? throw new InvalidOperationException("SubscriptionDescriptor.TopicName must be set.");
        var subscriptionName = ResolveSubscriptionName(subscription);
        var consumerId = CreateConsumerId(subscriptionName);

        RuntimeSubscriptionLease CreateLease(Action release, Action heartbeat = null, TimeSpan? heartbeatInterval = null)
        {
            var lease = new RuntimeSubscriptionLease(
                topic,
                subscriptionName,
                consumerId,
                cancellationToken,
                release,
                () => _activeConsumers.TryRemove(consumerId, out _),
                heartbeat,
                heartbeatInterval);
            _activeConsumers[consumerId] = lease;
            return lease;
        }

        return subscription.SubscriptionType switch
        {
            SubscriptionType.Exclusive => AcquireExclusive(topic, subscriptionName, consumerId, CreateLease),
            SubscriptionType.Shared => AcquireShared(topic, subscriptionName, consumerId, CreateLease),
            SubscriptionType.Failover => AcquireFailover(topic, subscriptionName, consumerId, CreateLease),
            SubscriptionType.KeyShared => AcquireKeyShared(topic, subscriptionName, consumerId, subscription.KeySharedBuckets, CreateLease),
            _ => null,
        };
    }

    public bool DisconnectConsumer(string topic, string subscriptionName, string consumerId)
    {
        if (!_activeConsumers.TryGetValue(consumerId, out var lease))
            return false;

        if (!string.Equals(lease.Topic, topic, StringComparison.Ordinal)
            || !string.Equals(lease.SubscriptionName, subscriptionName, StringComparison.Ordinal))
            return false;

        lease.Dispose();
        return true;
    }

    private RuntimeSubscriptionLease AcquireExclusive(
        string topic,
        string subscriptionName,
        string consumerId,
        Func<Action, Action, TimeSpan?, RuntimeSubscriptionLease> createLease)
    {
        if (!_exclusiveManager.TryAcquire(topic, subscriptionName, consumerId))
        {
            throw new InvalidOperationException(
                $"Exclusive subscription '{subscriptionName}' on topic '{topic}' is already held by another consumer.");
        }

        return createLease(() =>
            _exclusiveManager.Release(topic, subscriptionName, consumerId), null, null);
    }

    private RuntimeSubscriptionLease AcquireShared(
        string topic,
        string subscriptionName,
        string consumerId,
        Func<Action, Action, TimeSpan?, RuntimeSubscriptionLease> createLease)
    {
        _sharedDispatcher.AddConsumer(topic, subscriptionName, consumerId);
        return createLease(() =>
            _sharedDispatcher.RemoveConsumer(topic, subscriptionName, consumerId), null, null);
    }

    private RuntimeSubscriptionLease AcquireFailover(
        string topic,
        string subscriptionName,
        string consumerId,
        Func<Action, Action, TimeSpan?, RuntimeSubscriptionLease> createLease)
    {
        _failoverManager.AddConsumer(topic, subscriptionName, consumerId, DefaultFailoverTimeout);
        return createLease(
            () => _failoverManager.RemoveConsumer(topic, subscriptionName, consumerId),
            () => _failoverManager.Heartbeat(topic, subscriptionName, consumerId),
            DefaultHeartbeatInterval);
    }

    private RuntimeSubscriptionLease AcquireKeyShared(
        string topic,
        string subscriptionName,
        string consumerId,
        int keySharedBuckets,
        Func<Action, Action, TimeSpan?, RuntimeSubscriptionLease> createLease)
    {
        _keySharedRouter.AddConsumer(
            topic,
            subscriptionName,
            consumerId,
            keySharedBuckets > 0 ? keySharedBuckets : 256);

        return createLease(() =>
            _keySharedRouter.RemoveConsumer(topic, subscriptionName, consumerId), null, null);
    }

    private string CreateConsumerId(string subscriptionName)
    {
        var sequence = Interlocked.Increment(ref _consumerSequence);
        return $"{_instanceId}:{subscriptionName}:{sequence}";
    }

    private static string ResolveSubscriptionName(SubscriptionDescriptor subscription)
    {
        if (!string.IsNullOrWhiteSpace(subscription.SubscriptionName))
            return subscription.SubscriptionName;

        if (!string.IsNullOrWhiteSpace(subscription.GroupPolicy?.GroupId))
            return subscription.GroupPolicy.GroupId;

        return subscription.TopicName
            ?? throw new InvalidOperationException("SubscriptionDescriptor.TopicName must be set.");
    }
}

internal sealed class RuntimeSubscriptionLease : IDisposable
{
    private readonly CancellationTokenSource _linkedCts;
    private readonly Action _release;
    private readonly Action _onDisposed;
    private readonly CancellationTokenSource _heartbeatCts;
    private readonly Task _heartbeatTask;
    private bool _disposed;

    public RuntimeSubscriptionLease(
        string topic,
        string subscriptionName,
        string consumerId,
        CancellationToken cancellationToken,
        Action release,
        Action onDisposed,
        Action heartbeat = null,
        TimeSpan? heartbeatInterval = null)
    {
        Topic = topic ?? throw new ArgumentNullException(nameof(topic));
        SubscriptionName = subscriptionName ?? throw new ArgumentNullException(nameof(subscriptionName));
        ConsumerId = consumerId ?? throw new ArgumentNullException(nameof(consumerId));
        _linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _release = release;
        _onDisposed = onDisposed;

        if (heartbeat is not null)
        {
            _heartbeatCts = new CancellationTokenSource();
            _heartbeatTask = Task.Run(
                () => RunHeartbeatAsync(
                    heartbeat,
                    heartbeatInterval ?? TimeSpan.FromSeconds(10),
                    _heartbeatCts.Token),
                _heartbeatCts.Token);
        }
    }

    public string Topic { get; }

    public string SubscriptionName { get; }

    public string ConsumerId { get; }

    public CancellationToken CancellationToken => _linkedCts.Token;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _linkedCts.Cancel();
        _heartbeatCts?.Cancel();

        // Best-effort wait for heartbeat task — don't block indefinitely
        try
        {
            _heartbeatTask?.Wait(TimeSpan.FromSeconds(5));
        }
        catch
        {
            // Task may have faulted or been cancelled — acceptable during shutdown
        }
        finally
        {
            _heartbeatCts?.Dispose();
            _linkedCts.Dispose();
        }

        try
        {
            _release?.Invoke();
        }
        catch
        {
            // Best-effort release.
        }

        try
        {
            _onDisposed?.Invoke();
        }
        catch
        {
            // Best-effort unregister.
        }
    }

    private static async Task RunHeartbeatAsync(Action heartbeat, TimeSpan interval, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            heartbeat();
        }
    }
}