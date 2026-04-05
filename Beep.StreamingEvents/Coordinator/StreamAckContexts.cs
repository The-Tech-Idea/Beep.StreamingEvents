using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents;

internal sealed class BrokerAckContext : IAckContext
{
    private readonly IBrokerAdapter _broker;
    private readonly BrokerAckRequest _request;

    internal BrokerAckContext(IBrokerAdapter broker, BrokerAckRequest request)
    {
        _broker = broker;
        _request = request;
    }

    internal static BrokerAckContext FromMessage(IBrokerAdapter broker, BrokerMessage message)
    {
        return new BrokerAckContext(
            broker,
            new BrokerAckRequest
            {
                Topic = message.Topic,
                Partition = message.Partition,
                Offset = message.Offset,
                AckHandle = message.AckHandle
            });
    }

    public Task AckAsync(CancellationToken cancellationToken = default) =>
        _broker.AckAsync(_request, cancellationToken);

    public Task NackAsync(bool requeue = true, CancellationToken cancellationToken = default) =>
        _broker.NackAsync(_request, requeue, cancellationToken);
}

/// <summary>
/// No-op ACK context used by paths that do not have a real broker handle.
/// </summary>
/// <remarks>
/// <para><b>R3-P5-03 G-1:</b> <c>RxConsumerAdapter</c> and any reactive-path consumer
/// receive <see cref="NoOpAckContext.Instance"/>. Calling <see cref="AckAsync"/> or
/// <see cref="NackAsync"/> has no effect — the message is <em>at-most-once</em> from
/// the broker's perspective. Consumers that require explicit acknowledgement must not
/// use the reactive stream path.</para>
/// </remarks>
internal sealed class NoOpAckContext : IAckContext
{
    internal static readonly NoOpAckContext Instance = new();

    private NoOpAckContext() { }

    public Task AckAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task NackAsync(bool requeue = true, CancellationToken cancellationToken = default) => Task.CompletedTask;
}