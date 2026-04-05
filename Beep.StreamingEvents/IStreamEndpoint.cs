using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents;

/// <summary>
/// Narrow contract exposing only publish and stream operations.
/// Used by edge adapters that need broker access without depending on the full
/// <see cref="EventStreamingCoordinator"/>.
/// </summary>
public interface IStreamEndpoint
{
    Task<PublishResult> PublishAsync<TPayload>(EventEnvelope<TPayload> envelope, CancellationToken cancellationToken = default);

    IAsyncEnumerable<ReceivedEvent<TPayload>> StreamAsync<TPayload>(
        SubscriptionDescriptor subscription,
        int channelCapacity = 256,
        [EnumeratorCancellation] CancellationToken cancellationToken = default);
}
