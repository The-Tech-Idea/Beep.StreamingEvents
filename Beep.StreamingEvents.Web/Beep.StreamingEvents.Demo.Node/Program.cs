using Microsoft.Extensions.Configuration;
using TheTechIdea.Beep.StreamandEvents;

// ─── Configuration ────────────────────────────────────────────────────────────
// Config hierarchy (last wins):
//   beep-node.json  →  BEEP_* environment variables
// AppHost passes BEEP_configFile to point each node at its own config file.
var configFile = Environment.GetEnvironmentVariable("BEEP_configFile") ?? "beep-node.json";

var configuration = new ConfigurationBuilder()
    .AddJsonFile(configFile, optional: true, reloadOnChange: false)
    .AddEnvironmentVariables("BEEP_")
    .Build();

var nodeId      = configuration["nodeId"]
                  ?? $"node-{Environment.MachineName.ToLowerInvariant()}";
var roleStr     = configuration["role"] ?? "Broker";
var metricsPort = int.TryParse(configuration["metricsPort"], out var p) ? p : 9090;
var adminHost   = configuration["adminHost"] ?? "localhost";
var otlpEndpoint = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");
var adminBaseUrl = $"http://{adminHost}:{metricsPort}";

bool isLeader = roleStr.Equals("ControllerBroker", StringComparison.OrdinalIgnoreCase);
var storageProvider = configuration["storageProvider"] ?? "memory";
var storageDataDir  = configuration["storage:file:dataDir"] ?? "(default)";

// ─── Banner ───────────────────────────────────────────────────────────────────
Console.WriteLine("╔════════════════════════════════════════════╗");
Console.WriteLine("║   Beep Streaming — 3-Node Cluster Demo     ║");
Console.WriteLine("╠════════════════════════════════════════════╣");
Console.WriteLine($"║  Node   : {nodeId,-35}║");
Console.WriteLine($"║  Role   : {(isLeader ? "★ ControllerBroker (Leader)" : $"  {roleStr} (Follower)"),-35}║");
Console.WriteLine($"║  Config : {configFile,-35}║");
Console.WriteLine($"║  Storage: {storageProvider,-35}║");
Console.WriteLine($"║  Admin  : {$"{adminBaseUrl}/info",-35}║");
Console.WriteLine($"║  Health : {$"{adminBaseUrl}/health",-35}║");
Console.WriteLine("╚════════════════════════════════════════════╝");

// ─── Cancellation ─────────────────────────────────────────────────────────────
using var cts = new CancellationTokenSource();
Console.CancelKeyPress         += (_, e) => { e.Cancel = true; cts.Cancel(); };
AppDomain.CurrentDomain.ProcessExit += (_, _) => { cts.Cancel(); Thread.Sleep(300); };

// ─── Build streaming node from config ─────────────────────────────────────────
// BuildStreamConfig translates IConfiguration keys into BeepStreamConfigFile format.
// ResolveProviders activates the configured storage backend (e.g. "file" provider).
// When storageProvider=file all three nodes share the same data directory, enabling
// true cross-process publish/subscribe via the 500 ms storage-poll loop.
var streamCfg = BeepStreamHostConfiguration.Create(key => configuration[key]);
var runtime = BeepStreamRuntimeFactory.Create(streamCfg, nodeId);
var node = runtime.Node;
var coordinator = runtime.Coordinator;
using var nodeRegistry = new FileBackedNodeRegistry();
await using var nodeInfoServer = new NodeInfoServer(node, nodeRegistry);

// ─── Start node ───────────────────────────────────────────────────────────────
await node.StartAsync(cts.Token);
await nodeInfoServer.StartAsync(metricsPort, adminHost, cts.Token);

if (nodeInfoServer.IsListening)
{
    Console.WriteLine($"[{nodeId}] Node started — {DateTime.UtcNow:HH:mm:ss} UTC");
    Console.WriteLine($"[{nodeId}] Admin endpoint ready → {adminBaseUrl}/info");
    Console.WriteLine($"[{nodeId}] Health endpoint ready → {adminBaseUrl}/health");
}
else
{
    Console.WriteLine($"[{nodeId}] Node started — {DateTime.UtcNow:HH:mm:ss} UTC");
    Console.WriteLine($"[{nodeId}] WARNING: Admin/health endpoints NOT available (port {metricsPort} in use). Node is fully operational.");
}

Console.WriteLine($"[{nodeId}] No topics assigned at startup. Node stays healthy and idle until topics are created through admin or external clients.");

// ─── Run concurrent loop tasks ────────────────────────────────────────────────
var tasks = new Task[]
{
    WatchLeadershipAsync(coordinator, nodeId, cts.Token),
    runtime.TierMigrationService?.RunAsync(cts.Token) ?? Task.CompletedTask,
};

try
{
    await Task.WhenAll(tasks);
}
catch (OperationCanceledException)
{
    // normal shutdown path
}
catch (Exception ex)
{
    Console.Error.WriteLine($"[{nodeId}] Fatal background task error: {ex}");
    return 1;
}
finally
{
    Console.WriteLine($"[{nodeId}] Shutting down…");
    await nodeInfoServer.StopAsync();
    await node.StopAsync();
    Console.WriteLine($"[{nodeId}] Stopped.");
}

return 0;

// ═════════════════════════════════════════════════════════════════════════════
// Task helpers
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Watches for in-process leadership changes and logs them.
/// Each isolated container elects itself as leader of its own single-node cluster.
/// In a real deployment with shared Redis, only one container would win.
/// </summary>
static async Task WatchLeadershipAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    try
    {
        // coordinator.StartAsync() already called StartLeadershipAsync() internally
        Console.WriteLine($"[{nodeId}] Watching for leadership events…");

        await foreach (var change in coordinator.WatchLeadershipAsync(ct).ConfigureAwait(false))
        {
            if (change.NewState == LeadershipState.Leading)
                Console.WriteLine($"[{nodeId}] ★★ ELECTED AS LEADER ★★ — broadcasting cluster events");
            else
                Console.WriteLine($"[{nodeId}]    Stepped down / following mode (state={change.NewState}).");
        }
    }
    catch (OperationCanceledException) { }
}

/// <summary>
/// Publishes a heartbeat event to the local "heartbeat" topic every 3 seconds.
/// All nodes publish; the ControllerBroker additionally marks its events as leader pulses.
/// </summary>
static async Task RunHeartbeatPublisherAsync(
    EventStreamingCoordinator coordinator, string nodeId, string role, CancellationToken ct)
{
    var seq = 0;
    while (!ct.IsCancellationRequested)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3), ct);

            var isLeaderRole = role.Equals("ControllerBroker", StringComparison.OrdinalIgnoreCase);
            var eventType    = isLeaderRole ? "node.leader-pulse" : "node.heartbeat";

            var envelope = new EventEnvelope<HeartbeatPayload>
            {
                Topic     = "heartbeat",
                EventType = eventType,
                Source    = nodeId,
                Payload   = new HeartbeatPayload(nodeId, role, ++seq, DateTime.UtcNow)
            };

            var result = await coordinator.PublishAsync(envelope, ct);

            var icon   = isLeaderRole ? "★" : "♥";
            var status = result.Success ? "OK" : $"FAIL({result.FailureReason})";
            Console.WriteLine($"[{nodeId}] {icon} {eventType} #{seq} published → {status}");
        }
        catch (OperationCanceledException) { break; }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[{nodeId}] Publish error: {ex.Message}");
        }
    }
}

/// <summary>
/// Subscribes to the local "heartbeat" topic and logs every received event.
/// Since the broker is in-process, this echoes the node's own events, demonstrating
/// that the pub/sub pipeline is working end-to-end within the container.
/// </summary>
static async Task RunEventConsumerAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    var subscription = new SubscriptionDescriptor
    {
        TopicName   = "heartbeat",
        GroupPolicy = new ConsumerGroupPolicy { GroupId = $"demo-consumer-{nodeId}" }
    };

    try
    {
        await coordinator.ConsumeAsync<HeartbeatPayload>(
            subscription,
            async (received, token) =>
            {
                var hb = received.Envelope.Payload;
                Console.WriteLine(
                    $"[{nodeId}] ← received {received.Envelope.EventType} " +
                    $"from {hb.NodeId} ({hb.Role}) seq={hb.Sequence} at {hb.Timestamp:HH:mm:ss}");

                return EventProcessingResult.Success(
                    received.Envelope.EventId,
                    received.Envelope.Topic,
                    TimeSpan.Zero);
            },
            cancellationToken: ct);
    }
    catch (OperationCanceledException) { }
}

// ─── Sample data producer (role-based) ──────────────────────────────────────
/// <summary>
/// Each node produces two topic streams based on role:
///   ControllerBroker → orders + payments
///   Broker           → sensors + inventory
///   Observer         → analytics + user-events
/// </summary>
static async Task RunSampleProducerAsync(
    EventStreamingCoordinator coordinator, string nodeId, string role, CancellationToken ct)
{
    (string a, string b) pair = role.Equals("ControllerBroker", StringComparison.OrdinalIgnoreCase)
        ? ("orders + payments", "")
        : role.Equals("Broker", StringComparison.OrdinalIgnoreCase)
            ? ("sensors + inventory", "")
            : ("analytics + user-events", "");

    Console.WriteLine($"[{nodeId}] Sample producers → {pair.a}");

    if (role.Equals("ControllerBroker", StringComparison.OrdinalIgnoreCase))
        await Task.WhenAll(ProduceOrdersAsync(coordinator, nodeId, ct),
                           ProducePaymentsAsync(coordinator, nodeId, ct));
    else if (role.Equals("Broker", StringComparison.OrdinalIgnoreCase))
        await Task.WhenAll(ProduceSensorsAsync(coordinator, nodeId, ct),
                           ProduceInventoryAsync(coordinator, nodeId, ct));
    else
        await Task.WhenAll(ProduceAnalyticsAsync(coordinator, nodeId, ct),
                           ProduceUserEventsAsync(coordinator, nodeId, ct));
}

static async Task ProduceOrdersAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    var rng       = new Random(42);
    var customers = new (string Id, string Name, string Country)[]
    {
        ("CUST-0042", "Acme Corp",         "US"),
        ("CUST-0117", "Globex Solutions",  "GB"),
        ("CUST-0233", "Initech LLC",        "DE"),
        ("CUST-0471", "Wayne Enterprises", "US"),
        ("CUST-0598", "Umbrella GmbH",     "CH"),
        ("CUST-0703", "Dunder Mifflin",    "US"),
        ("CUST-0812", "Stark Industries",  "US"),
        ("CUST-0934", "Prestige Worldwide","AU"),
    };
    var products = new (string Sku, string Name, decimal Price)[]
    {
        ("SKU-BEEP-001", "Beep Core License",      99.00m),
        ("SKU-BEEP-002", "StreamKit Enterprise",  499.00m),
        ("SKU-BEEP-003", "DataSync Pro (Annual)", 299.00m),
        ("SKU-BEEP-004", "EventBus Connector",    149.00m),
        ("SKU-BEEP-005", "Analytics Dashboard",   199.00m),
        ("SKU-BEEP-006", "Schema Registry Add-on", 79.00m),
        ("SKU-BEEP-007", "Geo-Replication Module",349.00m),
        ("SKU-BEEP-008", "Support SLA – Premium", 599.00m),
    };
    var methods  = new[] { "VISA", "MASTERCARD", "AMEX", "WIRE", "PAYPAL", "STRIPE" };
    var statuses = new[] { "pending", "confirmed", "processing", "shipped", "delivered" };
    var seq = 0;

    while (!ct.IsCancellationRequested)
    {
        try
        {
            await Task.Delay(BusinessHoursDelay(rng, baseSeconds: 4, peakSeconds: 1), ct);

            var qty   = rng.Next(1, 5);
            var (sku, pName, unitPrice) = products[rng.Next(products.Length)];
            var (custId, custName, ccy) = customers[rng.Next(customers.Length)];
            var total = Math.Round(unitPrice * qty * (decimal)(0.9 + rng.NextDouble() * 0.2), 2);

            var order = new OrderPayload(
                OrderId:       $"ORD-{++seq:D6}",
                CustomerId:    custId,
                CustomerName:  custName,
                Sku:           sku,
                Product:       pName,
                Quantity:      qty,
                UnitPrice:     unitPrice,
                TotalAmount:   total,
                Currency:      ccy == "DE" || ccy == "CH" ? "EUR" : ccy == "GB" ? "GBP" : ccy == "AU" ? "AUD" : "USD",
                PaymentMethod: methods[rng.Next(methods.Length)],
                Status:        statuses[rng.Next(statuses.Length)],
                Region:        ccy == "US" ? "us-east-1" : ccy is "DE" or "CH" or "GB" ? "eu-west-1" : "ap-southeast-1",
                OrderedAt:     DateTime.UtcNow);

            var result = await coordinator.PublishAsync(new EventEnvelope<OrderPayload>
            {
                Topic     = "orders",
                EventType = "order.placed",
                Source    = nodeId,
                Payload   = order
            }, ct);

            var icon = order.TotalAmount > 400 ? "💰" : "🛒";
            Console.WriteLine(
                $"[{nodeId}] {icon} ORDER  {order.OrderId} | {order.Product,-28}" +
                $" | {order.Currency} {order.TotalAmount,9:F2} ×{qty}" +
                $" | {order.Status,-11} | {order.PaymentMethod,-12}" +
                $" | {(result.Success ? "✓" : $"✗ {result.FailureReason}")}");
        }
        catch (OperationCanceledException) { break; }
        catch (Exception ex) { Console.Error.WriteLine($"[{nodeId}] Order producer error: {ex.Message}"); }
    }
}

static async Task ProduceSensorsAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    var rng = new Random(nodeId.GetHashCode());
    var sensors = new (string Id, string Rack, string Location, string DeviceType)[]
    {
        ("THERM-A1-R01", "rack-01", "DC-Virginia-A",  "server-room"),
        ("THERM-A2-R01", "rack-01", "DC-Virginia-A",  "server-room"),
        ("THERM-B1-R02", "rack-02", "DC-Ohio-B",      "cooling-zone"),
        ("THERM-C1-R01", "rack-01", "DC-Dublin-C",    "edge-switch"),
        ("THERM-D1-E01", "edge-01", "Edge-Seattle",   "iot-gateway"),
        ("THERM-D2-E02", "edge-02", "Edge-London",    "iot-gateway"),
    };
    var seq = 0;

    while (!ct.IsCancellationRequested)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2), ct);

            var (sid, rack, loc, type) = sensors[rng.Next(sensors.Length)];
            var isAnomaly  = rng.Next(100) < 5;
            var temp = isAnomaly
                ? Math.Round(37.0 + rng.NextDouble() * 12, 1)  // anomaly: 37–49°C
                : Math.Round(18.0 + rng.NextDouble() * 14, 1); // normal: 18–32°C
            var hum  = Math.Round(30.0 + rng.NextDouble() * 45, 1);
            var volt = Math.Round(220.0 + (rng.NextDouble() - 0.5) * 10, 2);

            var reading = new SensorPayload(
                SensorId:    $"{sid}-{++seq:D5}",
                DeviceType:  type,
                Location:    loc,
                Rack:        rack,
                Temperature: temp,
                Humidity:    hum,
                VoltageV:    volt,
                IsAnomaly:   isAnomaly,
                ReadingAt:   DateTime.UtcNow);

            var result = await coordinator.PublishAsync(new EventEnvelope<SensorPayload>
            {
                Topic     = "sensors",
                EventType = isAnomaly ? "sensor.anomaly" : "sensor.reading",
                Source    = nodeId,
                Payload   = reading
            }, ct);

            var tag = isAnomaly ? " ‼ ANOMALY" : temp > 30 ? " ⚠ WARM" : "";
            Console.WriteLine(
                $"[{nodeId}] 🌡 SENSOR {reading.SensorId,-22} | {loc,-16}" +
                $" | rack={rack} | T={temp,5:F1}°C H={hum,4:F1}% V={volt,6:F1}V{tag}" +
                $" | {(result.Success ? "✓" : $"✗ {result.FailureReason}")}");
        }
        catch (OperationCanceledException) { break; }
        catch (Exception ex) { Console.Error.WriteLine($"[{nodeId}] Sensor producer error: {ex.Message}"); }
    }
}

static async Task ProduceAnalyticsAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    var rng     = new Random(nodeId.GetHashCode());
    var pages   = new (string Path, string Section)[]
    {
        ("/",                          "homepage"),
        ("/pricing",                   "pricing"),
        ("/docs/quickstart",           "docs"),
        ("/docs/api",                  "docs"),
        ("/products/stream-kit",       "product"),
        ("/products/analytics-dash",   "product"),
        ("/blog/real-time-analytics",  "blog"),
        ("/blog/kafka-vs-beep",        "blog"),
        ("/checkout",                  "funnel"),
        ("/signup",                    "funnel"),
    };
    var browsers = new[] { "Chrome/120", "Firefox/121", "Edge/119", "Safari/17", "Chrome/119" };
    var devices  = new[] { "desktop", "desktop", "desktop", "mobile", "tablet" };
    var sources  = new[] { "organic", "paid_search", "email", "direct", "referral", "social" };
    var seq = 0;

    while (!ct.IsCancellationRequested)
    {
        try
        {
            await Task.Delay(BusinessHoursDelay(rng, baseSeconds: 3, peakSeconds: 1), ct);
            _ = seq; // used below

            var (path, section) = pages[rng.Next(pages.Length)];
            var device   = devices[rng.Next(devices.Length)];
            var browser  = browsers[rng.Next(browsers.Length)];
            var source   = sources[rng.Next(sources.Length)];
            var duration = device == "mobile" ? rng.Next(300, 8000) : rng.Next(600, 18000);

            var view = new PageViewPayload(
                PagePath:      path,
                Section:       section,
                UserId:        rng.Next(100) < 70 ? $"USR-{rng.Next(1, 5000):D5}" : "anonymous",
                Browser:       browser,
                Device:        device,
                TrafficSource: source,
                DurationMs:    duration,
                IsConversion:  path == "/checkout" && rng.Next(100) < 30,
                ViewedAt:      DateTime.UtcNow);
            seq++;

            var result = await coordinator.PublishAsync(new EventEnvelope<PageViewPayload>
            {
                Topic     = "analytics",
                EventType = view.IsConversion ? "checkout.completed" : "page.viewed",
                Source    = nodeId,
                Payload   = view
            }, ct);

            var conv = view.IsConversion ? " 🏆 CONVERSION" : "";
            Console.WriteLine(
                $"[{nodeId}] 📊 ANALYT {view.PagePath,-28} | {view.Browser,-12}" +
                $" | {view.Device,-8} | {view.TrafficSource,-8} | {duration,6}ms" +
                $" | {view.UserId,-14}{conv}" +
                $" | {(result.Success ? "✓" : $"✗ {result.FailureReason}")}");
        }
        catch (OperationCanceledException) { break; }
        catch (Exception ex) { Console.Error.WriteLine($"[{nodeId}] Analytics producer error: {ex.Message}"); }
    }
}

// ─── Sample data consumers (all nodes subscribe to all 6 topics) ──────────────

static async Task RunOrderConsumerAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    var sub = new SubscriptionDescriptor
    {
        TopicName   = "orders",
        GroupPolicy = new ConsumerGroupPolicy { GroupId = $"order-processor-v1-{nodeId}" }
    };
    try
    {
        await coordinator.ConsumeAsync<OrderPayload>(sub, async (received, _) =>
        {
            var o = received.Envelope.Payload;
            Console.WriteLine(
                $"[{nodeId}] < ORDER  {o.OrderId} | {o.Product,-28}" +
                $" | {o.Currency} {o.TotalAmount,9:F2} | {o.Status,-11} | {o.PaymentMethod,-12}" +
                $" | via {received.Envelope.Source}");
            return EventProcessingResult.Success(
                received.Envelope.EventId, received.Envelope.Topic, TimeSpan.Zero);
        }, cancellationToken: ct);
    }
    catch (OperationCanceledException) { }
}

static async Task RunSensorConsumerAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    var sub = new SubscriptionDescriptor
    {
        TopicName   = "sensors",
        GroupPolicy = new ConsumerGroupPolicy { GroupId = $"sensor-monitor-v1-{nodeId}" }
    };
    try
    {
        await coordinator.ConsumeAsync<SensorPayload>(sub, async (received, _) =>
        {
            var s     = received.Envelope.Payload;
            var alert = s.IsAnomaly ? " *** ANOMALY ALERT ***" : s.Temperature > 30 ? " (warm)" : string.Empty;
            Console.WriteLine(
                $"[{nodeId}] < SENSOR {s.SensorId,-22}" +
                $" | T={s.Temperature:F1}°C H={s.Humidity:F1}% V={s.VoltageV:F1}V" +
                $" | {s.Location} | via {received.Envelope.Source}{alert}");
            return EventProcessingResult.Success(
                received.Envelope.EventId, received.Envelope.Topic, TimeSpan.Zero);
        }, cancellationToken: ct);
    }
    catch (OperationCanceledException) { }
}

static async Task RunAnalyticsConsumerAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    var sub = new SubscriptionDescriptor
    {
        TopicName   = "analytics",
        GroupPolicy = new ConsumerGroupPolicy { GroupId = $"analytics-reader-v1-{nodeId}" }
    };
    try
    {
        await coordinator.ConsumeAsync<PageViewPayload>(sub, async (received, _) =>
        {
            var v    = received.Envelope.Payload;
            var conv = v.IsConversion ? " [CONVERSION]" : string.Empty;
            Console.WriteLine(
                $"[{nodeId}] < ANALYT {v.PagePath,-28}" +
                $" | {v.Browser,-12} | {v.Device,-8} | {v.DurationMs,6}ms" +
                $" | {v.UserId,-14} | via {received.Envelope.Source}{conv}");
            return EventProcessingResult.Success(
                received.Envelope.EventId, received.Envelope.Topic, TimeSpan.Zero);
        }, cancellationToken: ct);
    }
    catch (OperationCanceledException) { }
}

static async Task RunPaymentConsumerAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    var sub = new SubscriptionDescriptor
    {
        TopicName   = "payments",
        GroupPolicy = new ConsumerGroupPolicy { GroupId = $"payment-ledger-v1-{nodeId}" }
    };
    try
    {
        await coordinator.ConsumeAsync<PaymentPayload>(sub, async (received, _) =>
        {
            var p     = received.Envelope.Payload;
            var err   = p.ErrorCode != null ? $" ERR={p.ErrorCode}" : string.Empty;
            Console.WriteLine(
                $"[{nodeId}] < PAYMENT {p.PaymentId} | {p.Gateway,-11}" +
                $" | {p.Currency} {p.Amount,9:F2} | {p.Status,-13}" +
                $" | via {received.Envelope.Source}{err}");
            return EventProcessingResult.Success(
                received.Envelope.EventId, received.Envelope.Topic, TimeSpan.Zero);
        }, cancellationToken: ct);
    }
    catch (OperationCanceledException) { }
}

static async Task RunInventoryConsumerAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    var sub = new SubscriptionDescriptor
    {
        TopicName   = "inventory",
        GroupPolicy = new ConsumerGroupPolicy { GroupId = $"inventory-sync-v1-{nodeId}" }
    };
    try
    {
        await coordinator.ConsumeAsync<InventoryPayload>(sub, async (received, _) =>
        {
            var i     = received.Envelope.Payload;
            var delta = i.QuantityDelta >= 0 ? $"+{i.QuantityDelta}" : $"{i.QuantityDelta}";
            Console.WriteLine(
                $"[{nodeId}] < INVENT {i.EventId} | {i.Sku,-14} | {i.Warehouse,-12}" +
                $" | {i.Action,-11} | qty {delta,4} → stock={i.NewStock,5}" +
                $" | via {received.Envelope.Source}");
            return EventProcessingResult.Success(
                received.Envelope.EventId, received.Envelope.Topic, TimeSpan.Zero);
        }, cancellationToken: ct);
    }
    catch (OperationCanceledException) { }
}

static async Task RunUserEventConsumerAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    var sub = new SubscriptionDescriptor
    {
        TopicName   = "user-events",
        GroupPolicy = new ConsumerGroupPolicy { GroupId = $"audit-log-v1-{nodeId}" }
    };
    try
    {
        await coordinator.ConsumeAsync<UserEventPayload>(sub, async (received, _) =>
        {
            var u = received.Envelope.Payload;
            Console.WriteLine(
                $"[{nodeId}] < USREVT {u.EventId} | {u.UserId,-12}" +
                $" | {u.Action,-18} | plan={u.Plan,-13} | {u.Region,-13}" +
                $" | via {received.Envelope.Source}");
            return EventProcessingResult.Success(
                received.Envelope.EventId, received.Envelope.Topic, TimeSpan.Zero);
        }, cancellationToken: ct);
    }
    catch (OperationCanceledException) { }
}

// ─── New business topic producers ─────────────────────────────────────────────

static async Task ProducePaymentsAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    var rng      = new Random(nodeId.GetHashCode() + 1);
    var gateways = new[] { "stripe", "paypal", "adyen", "braintree", "worldpay" };
    var allStatuses = new[] { "authorized", "captured", "declined", "refunded", "chargebacked" };
    var seq = 0;

    while (!ct.IsCancellationRequested)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2.5 + rng.NextDouble() * 3), ct);

            var amount  = Math.Round(rng.NextDouble() * 980 + 20, 2);
            var gateway = gateways[rng.Next(gateways.Length)];
            var status  = rng.Next(100) < 85 ? "authorized" : allStatuses[rng.Next(2, allStatuses.Length)];

            var payment = new PaymentPayload(
                PaymentId:   $"PAY-{++seq:D7}",
                OrderRef:    $"ORD-{rng.Next(1, seq + 1):D6}",
                Amount:      (decimal)amount,
                Currency:    "USD",
                Gateway:     gateway,
                Status:      status,
                ErrorCode:   status == "declined" ? $"ERR-{rng.Next(1000):D4}" : null,
                ProcessedAt: DateTime.UtcNow);

            var result = await coordinator.PublishAsync(new EventEnvelope<PaymentPayload>
            {
                Topic     = "payments",
                EventType = $"payment.{status}",
                Source    = nodeId,
                Payload   = payment
            }, ct);

            var icon = status == "authorized" ? "✅" : status == "declined" ? "❌" : "🔄";
            Console.WriteLine(
                $"[{nodeId}] {icon} PAYMENT {payment.PaymentId} | {gateway,-11}" +
                $" | USD {payment.Amount,9:F2} | {status,-13}" +
                $" | {(payment.ErrorCode ?? "-"),-20}" +
                $" | {(result.Success ? "✓" : $"✗ {result.FailureReason}")}");

            // Write failed payments to the DLQ topic
            if (status == "declined")
            {
                await coordinator.PublishAsync(new EventEnvelope<PaymentPayload>
                {
                    Topic     = "payments.dlq",
                    EventType = "payment.failed",
                    Source    = nodeId,
                    Payload   = payment
                }, ct).ConfigureAwait(false);
                Console.WriteLine($"[{nodeId}]   → DLQ  payments.dlq ← {payment.PaymentId} (declined)");
            }
        }
        catch (OperationCanceledException) { break; }
        catch (Exception ex) { Console.Error.WriteLine($"[{nodeId}] Payment producer error: {ex.Message}"); }
    }
}

static async Task ProduceInventoryAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    var rng        = new Random(nodeId.GetHashCode() + 2);
    var skus       = new[] { "SKU-BEEP-001", "SKU-BEEP-002", "SKU-BEEP-003", "SKU-BEEP-004",
                             "SKU-BEEP-005", "SKU-BEEP-006", "SKU-BEEP-007", "SKU-BEEP-008" };
    var warehouses = new[] { "WH-US-EAST", "WH-EU-WEST", "WH-AP-SOUTH" };
    var actions    = new[] { "reserved", "fulfilled", "restocked", "returned", "adjusted" };
    var seq = 0;

    while (!ct.IsCancellationRequested)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3.5 + rng.NextDouble() * 3), ct);

            var sku    = skus[rng.Next(skus.Length)];
            var action = actions[rng.Next(actions.Length)];
            var delta  = action is "fulfilled" or "reserved" ? -rng.Next(1, 10) : rng.Next(1, 50);

            var inv = new InventoryPayload(
                EventId:       $"INV-{++seq:D6}",
                Sku:           sku,
                Warehouse:     warehouses[rng.Next(warehouses.Length)],
                Action:        action,
                QuantityDelta: delta,
                NewStock:      Math.Max(0, 100 + rng.Next(-50, 200) + delta),
                OccurredAt:    DateTime.UtcNow);

            var result = await coordinator.PublishAsync(new EventEnvelope<InventoryPayload>
            {
                Topic     = "inventory",
                EventType = $"inventory.{action}",
                Source    = nodeId,
                Payload   = inv
            }, ct);

            var arrow = delta >= 0 ? "+" : "";
            Console.WriteLine(
                $"[{nodeId}] 📦 INVENT {inv.EventId} | {sku,-14} | {inv.Warehouse,-12}" +
                $" | {action,-11} | qty {arrow}{delta} → stock={inv.NewStock}" +
                $" | {(result.Success ? "✓" : $"✗ {result.FailureReason}")}");
        }
        catch (OperationCanceledException) { break; }
        catch (Exception ex) { Console.Error.WriteLine($"[{nodeId}] Inventory producer error: {ex.Message}"); }
    }
}

static async Task ProduceUserEventsAsync(
    EventStreamingCoordinator coordinator, string nodeId, CancellationToken ct)
{
    var rng     = new Random(nodeId.GetHashCode() + 3);
    var actions = new[] { "login", "logout", "signup", "profile_update",
                          "password_reset", "mfa_enabled", "api_key_created", "plan_upgraded" };
    var plans   = new[] { "free", "starter", "professional", "enterprise" };
    var regions = new[] { "us-east-1", "eu-west-1", "ap-southeast-1" };
    var seq = 0;

    while (!ct.IsCancellationRequested)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2 + rng.NextDouble() * 4), ct);

            var action = actions[rng.Next(actions.Length)];
            var ue = new UserEventPayload(
                EventId:    $"UEV-{++seq:D6}",
                UserId:     $"USR-{rng.Next(1, 5000):D5}",
                Action:     action,
                Plan:       plans[rng.Next(plans.Length)],
                Region:     regions[rng.Next(regions.Length)],
                UserAgent:  $"BeepClient/3.{rng.Next(0, 5)}",
                OccurredAt: DateTime.UtcNow);

            var result = await coordinator.PublishAsync(new EventEnvelope<UserEventPayload>
            {
                Topic     = "user-events",
                EventType = $"user.{action.Replace('_', '.')}",
                Source    = nodeId,
                Payload   = ue
            }, ct);

            var icon = action is "signup" or "plan_upgraded" ? "🆕" : action == "login" ? "👤" : "🔧";
            Console.WriteLine(
                $"[{nodeId}] {icon} USREVT {ue.EventId} | {ue.UserId,-12}" +
                $" | {action,-18} | plan={ue.Plan,-13} | {ue.Region,-13}" +
                $" | {(result.Success ? "✓" : $"✗ {result.FailureReason}")}");
        }
        catch (OperationCanceledException) { break; }
        catch (Exception ex) { Console.Error.WriteLine($"[{nodeId}] UserEvents producer error: {ex.Message}"); }
    }
}

// ─── Utility helpers ──────────────────────────────────────────────────────────

/// <summary>
/// Simulates business-hours traffic burst: shorter delay 08:00–18:00, longer at night.
/// </summary>
static TimeSpan BusinessHoursDelay(Random rng, double baseSeconds, double peakSeconds)
{
    var hour    = DateTime.Now.Hour;
    var isPeak  = hour >= 8 && hour < 18;
    var seconds = isPeak
        ? peakSeconds  + rng.NextDouble() * peakSeconds
        : baseSeconds  + rng.NextDouble() * baseSeconds * 2;
    return TimeSpan.FromSeconds(seconds);
}

// ─── Payload models ───────────────────────────────────────────────────────────

/// <summary>Heartbeat payload published by every node every 3 seconds.</summary>
internal record HeartbeatPayload(string NodeId, string Role, int Sequence, DateTime Timestamp);

/// <summary>E-commerce order event produced by the ControllerBroker (leader) node.</summary>
internal record OrderPayload(
    string OrderId, string CustomerId, string CustomerName,
    string Sku, string Product, int Quantity,
    decimal UnitPrice, decimal TotalAmount,
    string Currency, string PaymentMethod,
    string Status, string Region, DateTime OrderedAt);

/// <summary>Payment authorisation / outcome event (ControllerBroker).</summary>
internal record PaymentPayload(
    string PaymentId, string OrderRef,
    decimal Amount, string Currency,
    string Gateway, string Status,
    string? ErrorCode, DateTime ProcessedAt);

/// <summary>IoT sensor telemetry produced by the Broker (follower-1) node.</summary>
internal record SensorPayload(
    string SensorId, string DeviceType, string Location, string Rack,
    double Temperature, double Humidity, double VoltageV,
    bool IsAnomaly, DateTime ReadingAt);

/// <summary>Warehouse inventory adjustment produced by the Broker (follower-1) node.</summary>
internal record InventoryPayload(
    string EventId, string Sku, string Warehouse,
    string Action, int QuantityDelta, int NewStock, DateTime OccurredAt);

/// <summary>Web analytics page-view event produced by the Observer (follower-2) node.</summary>
internal record PageViewPayload(
    string PagePath, string Section, string UserId,
    string Browser, string Device, string TrafficSource,
    int DurationMs, bool IsConversion, DateTime ViewedAt);

/// <summary>User lifecycle event produced by the Observer (follower-2) node.</summary>
internal record UserEventPayload(
    string EventId, string UserId, string Action,
    string Plan, string Region, string UserAgent, DateTime OccurredAt);
