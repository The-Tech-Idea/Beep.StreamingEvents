using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Web.ApiService.Services;

/// <summary>
/// Background service that pumps demo traffic through the ApiService coordinator
/// after the required topics have been created through the admin surface.
/// Publishes orders, sensor readings, and page-views on three topics and
/// subscribes consumers on each, which drives the consumer-lag monitor.
/// </summary>
public sealed class DemoDataService : BackgroundService
{
    private readonly EventStreamingCoordinator _coordinator;
    private readonly IStreamStorageProvider _storageProvider;
    private readonly ILogger<DemoDataService> _logger;

    public DemoDataService(
        EventStreamingCoordinator coordinator,
        IStreamStorageProvider storageProvider,
        ILogger<DemoDataService> logger)
    {
        _coordinator = coordinator;
        _storageProvider = storageProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!await WaitForCoordinatorStartAsync(stoppingToken).ConfigureAwait(false))
            return;

        var demoTopics = DemoTopicBootstrapper.CreateApiServiceTopics();

        try
        {
            _logger.LogInformation(
                "Waiting for admin-created demo topics: {Topics}",
                string.Join(", ", demoTopics.Select(topic => topic.TopicName)));

            await DemoTopicBootstrapper.WaitForTopicsAsync(
                _coordinator,
                _storageProvider,
                demoTopics,
                cancellationToken: stoppingToken).ConfigureAwait(false);

            _logger.LogInformation("Demo topics detected. Starting demo traffic.");
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not observe admin-created demo topics.");
            return;
        }

        // Start all producers and consumers concurrently
        await Task.WhenAll(
            ProduceOrdersAsync(stoppingToken),
            ProduceSensorsAsync(stoppingToken),
            ProduceAnalyticsAsync(stoppingToken),
            ProduceHeartbeatAsync(stoppingToken),
            ConsumeAsync<OrderPayload>("orders", "admin-orders-group", stoppingToken),
            ConsumeAsync<SensorPayload>("sensors", "admin-sensors-group", stoppingToken),
            ConsumeAsync<PageViewPayload>("analytics", "admin-analytics-group", stoppingToken),
            ConsumeAsync<HeartbeatPayload>("heartbeat", "admin-heartbeat-group", stoppingToken)
        ).ConfigureAwait(false);
    }

    private async Task<bool> WaitForCoordinatorStartAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 80 && !cancellationToken.IsCancellationRequested; attempt++)
        {
            if (_coordinator.GetHealth("__demo_bootstrap__").Status != StreamHealthStatus.Unhealthy)
                return true;

            await Task.Delay(250, cancellationToken).ConfigureAwait(false);
        }

        if (!cancellationToken.IsCancellationRequested)
            _logger.LogWarning("DemoDataService timed out waiting for the coordinator to start.");

        return false;
    }

    // ── Producers ─────────────────────────────────────────────────────────────

    private async Task ProduceOrdersAsync(CancellationToken ct)
    {
        var seq = 0;
        var statuses = new[] { "pending", "confirmed", "shipped", "delivered" };
        var products = new[] { "Widget Pro", "Gadget X", "Sensor Kit", "Control Unit", "Display Panel" };
        var customers = new[] { "cust-001", "cust-042", "cust-007", "cust-099", "cust-115" };
        var rng = Random.Shared;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _coordinator.PublishAsync(new EventEnvelope<OrderPayload>
                {
                    Topic     = "orders",
                    EventType = "order.placed",
                    Source    = "api-service-demo",
                    Payload   = new OrderPayload(
                        OrderId:    $"ORD-{++seq:D5}",
                        CustomerId: customers[rng.Next(customers.Length)],
                        Product:    products[rng.Next(products.Length)],
                        Amount:     (decimal)Math.Round(rng.NextDouble() * 500 + 10, 2),
                        Status:     statuses[rng.Next(statuses.Length)],
                        OrderedAt:  DateTime.UtcNow)
                }, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _logger.LogDebug(ex, "Demo order publish failed"); }

            await Task.Delay(TimeSpan.FromSeconds(4), ct)
                .ContinueWith(_ => { }, CancellationToken.None)
                .ConfigureAwait(false);
        }
    }

    private async Task ProduceSensorsAsync(CancellationToken ct)
    {
        var seq = 0;
        var locations = new[] { "floor-1", "floor-2", "server-room", "warehouse", "rooftop" };
        var rng = Random.Shared;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _coordinator.PublishAsync(new EventEnvelope<SensorPayload>
                {
                    Topic     = "sensors",
                    EventType = "sensor.reading",
                    Source    = "api-service-demo",
                    Payload   = new SensorPayload(
                        SensorId:   $"SEN-{++seq % 10:D3}",
                        Location:   locations[rng.Next(locations.Length)],
                        Temperature: Math.Round(18 + rng.NextDouble() * 15, 1),
                        Humidity:   Math.Round(40 + rng.NextDouble() * 30, 1),
                        ReadingAt:  DateTime.UtcNow)
                }, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _logger.LogDebug(ex, "Demo sensor publish failed"); }

            await Task.Delay(TimeSpan.FromSeconds(2), ct)
                .ContinueWith(_ => { }, CancellationToken.None)
                .ConfigureAwait(false);
        }
    }

    private async Task ProduceAnalyticsAsync(CancellationToken ct)
    {
        var seq = 0;
        var pages = new[] { "/dashboard", "/topics", "/consumers", "/messages", "/metrics" };
        var browsers = new[] { "Chrome", "Firefox", "Edge", "Safari" };
        var rng = Random.Shared;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _coordinator.PublishAsync(new EventEnvelope<PageViewPayload>
                {
                    Topic     = "analytics",
                    EventType = "page.viewed",
                    Source    = "api-service-demo",
                    Payload   = new PageViewPayload(
                        PagePath:   pages[rng.Next(pages.Length)],
                        UserId:     $"user-{++seq % 20:D3}",
                        Browser:    browsers[rng.Next(browsers.Length)],
                        DurationMs: rng.Next(200, 8000),
                        ViewedAt:   DateTime.UtcNow)
                }, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _logger.LogDebug(ex, "Demo analytics publish failed"); }

            await Task.Delay(TimeSpan.FromSeconds(3), ct)
                .ContinueWith(_ => { }, CancellationToken.None)
                .ConfigureAwait(false);
        }
    }

    private async Task ProduceHeartbeatAsync(CancellationToken ct)
    {
        var seq = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _coordinator.PublishAsync(new EventEnvelope<HeartbeatPayload>
                {
                    Topic     = "heartbeat",
                    EventType = "node.heartbeat",
                    Source    = "api-service-demo",
                    Payload   = new HeartbeatPayload(
                        NodeId:    "api-service",
                        Role:      "ControllerBroker",
                        Sequence:  ++seq,
                        Timestamp: DateTime.UtcNow)
                }, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _logger.LogDebug(ex, "Demo heartbeat publish failed"); }

            await Task.Delay(TimeSpan.FromSeconds(3), ct)
                .ContinueWith(_ => { }, CancellationToken.None)
                .ConfigureAwait(false);
        }
    }

    // ── Generic consumer ──────────────────────────────────────────────────────

    private Task ConsumeAsync<T>(string topic, string group, CancellationToken ct) =>
        Task.Run(async () =>
        {
            var sub = new SubscriptionDescriptor
            {
                TopicName   = topic,
                GroupPolicy = new ConsumerGroupPolicy { GroupId = group, MaxConcurrency = 1 }
            };

            try
            {
                await _coordinator.ConsumeAsync<T>(
                    sub,
                    (received, _) =>
                    {
                        _logger.LogDebug("[demo-consumer] {Topic} ← {EventType} from {Source}",
                            topic, received.Envelope.EventType, received.Envelope.Source);
                        return Task.FromResult(EventProcessingResult.Success(
                            received.Envelope.EventId, topic, TimeSpan.Zero));
                    },
                    cancellationToken: ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { _logger.LogDebug(ex, "Demo consumer {Group} error", group); }
        }, ct);
}

// ── Payload records (mirrored from Demo.Node so ApiService is self-contained) ──

internal record OrderPayload(string OrderId, string CustomerId, string Product, decimal Amount, string Status, DateTime OrderedAt);
internal record SensorPayload(string SensorId, string Location, double Temperature, double Humidity, DateTime ReadingAt);
internal record PageViewPayload(string PagePath, string UserId, string Browser, int DurationMs, DateTime ViewedAt);
internal record HeartbeatPayload(string NodeId, string Role, int Sequence, DateTime Timestamp);
