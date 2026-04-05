using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents;

internal sealed class StreamCoordinatorExtensionsRuntime : IDisposable
{
    private readonly IBrokerAdapter _broker;
    private readonly IEventSerializer _serializer;
    private readonly IBrokerAdminClient? _defaultAdminClient;

    private StreamReplayCoordinator? _replayer;
    private OutboxDispatcherService? _outboxDispatcher;

    public StreamCoordinatorExtensionsRuntime(
        IBrokerAdapter broker,
        IEventSerializer serializer,
        IBrokerAdminClient? defaultAdminClient)
    {
        _broker = broker ?? throw new ArgumentNullException(nameof(broker));
        _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        _defaultAdminClient = defaultAdminClient;
    }

    public Task<ReplayResult> ReplayAsync<T>(
        ReplayRequest request,
        Func<ReceivedEvent<T>, CancellationToken, Task> handler,
        CancellationToken cancellationToken = default)
    {
        var replayer = _replayer ?? throw new InvalidOperationException(
            "Replay not enabled. Call EnableReplay() before using ReplayAsync.");
        return replayer.ReplayAsync(request, handler, cancellationToken);
    }

    public void EnableReplay(IBrokerAdminClient? adminClient = null)
    {
        _replayer = new StreamReplayCoordinator(_broker, _serializer, adminClient ?? _defaultAdminClient);
    }

    public ManagedConsumerBuilder<T> CreateManagedConsumer<T>(string topic, string? consumerGroup = null)
    {
        return new ManagedConsumerBuilder<T>(
            _broker,
            _serializer,
            topic,
            consumerGroup ?? $"managed-{topic}");
    }

    public void EnableOutbox(IOutboxStore store, TimeSpan? pollInterval = null, int batchSize = 50)
    {
        ArgumentNullException.ThrowIfNull(store);

        _outboxDispatcher?.Dispose();
        _outboxDispatcher = new OutboxDispatcherService(
            store,
            _broker,
            _serializer,
            batchSize,
            pollInterval: pollInterval);
        _outboxDispatcher.Start();
    }

    public void Dispose()
    {
        _outboxDispatcher?.Dispose();
        _outboxDispatcher = null;
    }
}