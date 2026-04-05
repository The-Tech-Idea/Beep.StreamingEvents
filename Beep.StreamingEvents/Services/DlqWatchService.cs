using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Polls a DLQ topic for new arrivals and fires a callback for each new envelope.
/// </summary>
public sealed class DlqWatchService
{
    private readonly IDlqReprocessor _dlq;
    private readonly TimeSpan _pollInterval;

    public DlqWatchService(IDlqReprocessor dlq, TimeSpan? pollInterval = null)
    {
        _dlq = dlq;
        _pollInterval = pollInterval ?? TimeSpan.FromSeconds(1);
    }

    /// <summary>
    /// Watches <paramref name="dlqTopic"/> for new messages until <paramref name="ct"/> is cancelled.
    /// <paramref name="onArrival"/> is called once per new envelope in arrival order.
    /// </summary>
    public async Task WatchAsync(
        string dlqTopic,
        Func<DlqEnvelope<object>, Task> onArrival,
        CancellationToken ct = default)
    {
        long lastDepth = await _dlq.GetDlqDepthAsync(dlqTopic, ct);

        using var timer = new PeriodicTimer(_pollInterval);
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
        {
            long newDepth = await _dlq.GetDlqDepthAsync(dlqTopic, ct);
            if (newDepth > lastDepth)
            {
                int delta = (int)Math.Min(newDepth - lastDepth, 500); // cap burst
                await foreach (var envelope in _dlq.PeekAsync(dlqTopic, delta, ct).ConfigureAwait(false))
                {
                    await onArrival(envelope).ConfigureAwait(false);
                }
                lastDepth = newDepth;
            }
        }
    }
}
