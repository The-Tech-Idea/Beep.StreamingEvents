using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents.Config;

// ═══════════════════════════════════════════════════════════════════════════════
//  PlaygroundMode — spins up a pre-configured in-memory node with demo topics,
//  sample data, and optional auto-shutdown for quick experimentation.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Spins up a pre-configured in-memory streaming node for quick experimentation.
/// Supports demo topics, sample data seeding, and optional auto-shutdown.
/// </summary>
public sealed class PlaygroundMode : IAsyncDisposable
{
    private readonly Func<string, IBeepStreamNode> _nodeFactory;
    private readonly Func<IBeepStreamNode, IBrokerAdapter> _brokerResolver;
    private readonly ILogger<PlaygroundMode>? _logger;
    private IBeepStreamNode _node;
    private IBrokerAdapter _broker;
    private CancellationTokenSource _shutdownCts;
    private Task _autoShutdownTask;
    private bool _disposed;

    public IBeepStreamNode Node => _node;
    public IReadOnlyList<string> DemoTopics { get; private set; } = Array.Empty<string>();

    public PlaygroundMode(
        Func<string, IBeepStreamNode>? nodeFactory = null,
        Func<IBeepStreamNode, IBrokerAdapter>? brokerResolver = null,
        ILogger<PlaygroundMode>? logger = null)
    {
        _nodeFactory    = nodeFactory    ?? (instanceId => BeepStreaming.CreateInMemory(instanceId));
        _brokerResolver = brokerResolver ?? GetBrokerFromNode;
        _logger         = logger;
    }

    /// <summary>
    /// Start a playground session with in-memory defaults, demo topics, and sample data.
    /// If <paramref name="options"/>.<see cref="PlaygroundOptions.AutoShutdownAfter"/> is set,
    /// the node shuts down automatically after that duration.
    /// </summary>
    public async Task StartAsync(PlaygroundOptions options = null, CancellationToken ct = default)
    {
        options ??= new PlaygroundOptions();

        _node   = _nodeFactory(options.InstanceId ?? "playground");
        _broker = _brokerResolver(_node);

        await _node.StartAsync(ct).ConfigureAwait(false);

        var topics = options.DemoTopics ?? new[] { "demo.orders", "demo.events", "demo.logs" };
        foreach (var topic in topics)
            await _broker.EnsureTopicAsync(new TopicDescriptor { TopicName = topic }, ct).ConfigureAwait(false);
        DemoTopics = topics.ToList();

        if (options.SeedSampleData)
            await SeedSampleDataAsync(topics, options.SampleMessageCount, ct).ConfigureAwait(false);

        if (options.AutoShutdownAfter.HasValue)
        {
            _shutdownCts = new CancellationTokenSource();
            _autoShutdownTask = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(options.AutoShutdownAfter.Value, _shutdownCts.Token).ConfigureAwait(false);
                    await DisposeCoreAsync(invokedByAutoShutdown: true).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "Playground auto-shutdown failed for instance {InstanceId}",
                        options.InstanceId ?? "playground");
                }
            });
        }
    }

    private async Task SeedSampleDataAsync(IEnumerable<string> topics, int countPerTopic, CancellationToken ct)
    {
        foreach (var topic in topics)
        {
            for (int i = 0; i < countPerTopic; i++)
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    id        = i,
                    timestamp = DateTime.UtcNow.AddSeconds(-countPerTopic + i),
                    message   = $"Sample message {i} for {topic}"
                });

                await _broker.PublishAsync(new BrokerPublishRequest
                {
                    Topic        = topic,
                    EventId      = $"seed-{topic}-{i}",
                    PayloadBytes = payload,
                    ContentType  = "application/json"
                }, ct).ConfigureAwait(false);
            }
        }
    }

    private static IBrokerAdapter GetBrokerFromNode(IBeepStreamNode node)
    {
        if (node is BeepStreamingNode bsn)
        {
            var coordinator = bsn.GetType().GetProperty("Coordinator",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?
                .GetValue(bsn);
            var brokerProp = coordinator?.GetType().GetProperty("Broker");
            if (brokerProp?.GetValue(coordinator) is IBrokerAdapter adapter)
                return adapter;
        }
        return new InMemoryBrokerAdapter();
    }

    public async ValueTask DisposeAsync()
        => await DisposeCoreAsync(invokedByAutoShutdown: false).ConfigureAwait(false);

    private async ValueTask DisposeCoreAsync(bool invokedByAutoShutdown)
    {
        if (_disposed) return;
        _disposed = true;
        _shutdownCts?.Cancel();
        if (!invokedByAutoShutdown && _autoShutdownTask != null)
        {
            try { await _autoShutdownTask.ConfigureAwait(false); }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Playground auto-shutdown task ended with an unexpected error");
            }
        }
        _shutdownCts?.Dispose();
        if (_node != null) await _node.DisposeAsync().ConfigureAwait(false);
    }
}
