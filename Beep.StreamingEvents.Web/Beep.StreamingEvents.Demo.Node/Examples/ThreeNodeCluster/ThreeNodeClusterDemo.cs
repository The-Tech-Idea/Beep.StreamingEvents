using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Demo.Shared;

namespace TheTechIdea.Beep.StreamandEvents.Demo.Examples.ThreeNodeCluster;

internal sealed class ThreeNodeClusterDemo : DemoNodeBase
{
    protected override async Task<int> ExecuteAsync(DemoNodeContext context, CancellationToken cancellationToken)
    {
        var nodeId = context.Options.NodeId;
        var coordinator = context.Coordinator;

        var tasks = new Task[]
        {
            WatchLeadershipAsync(coordinator, nodeId, cancellationToken),
            context.Runtime.TierMigrationService?.RunAsync(cancellationToken) ?? Task.CompletedTask,
        };

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return 0;
    }

    /// <summary>
    /// Watches for in-process leadership changes and logs them.
    /// Each isolated container elects itself as leader of its own single-node cluster.
    /// In a real deployment with shared Redis, only one container would win.
    /// </summary>
    private static async Task WatchLeadershipAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        try
        {
            Console.WriteLine($"[{nodeId}] Watching for leadership events…");

            await foreach (var change in coordinator.WatchLeadershipAsync(ct).ConfigureAwait(false))
            {
                if (change.NewState == LeadershipState.Leading)
                {
                    Console.WriteLine($"[{nodeId}] ★★ ELECTED AS LEADER ★★ — broadcasting cluster events");
                }
                else
                {
                    Console.WriteLine($"[{nodeId}]    Stepped down / following mode (state={change.NewState}).");
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// Publishes a heartbeat event to the local "heartbeat" topic every 3 seconds.
    /// All nodes publish; the ControllerBroker additionally marks its events as leader pulses.
    /// </summary>
    private static async Task RunHeartbeatPublisherAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        string role,
        CancellationToken ct)
    {
        var seq = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3), ct);

                var isLeaderRole = role.Equals("ControllerBroker", StringComparison.OrdinalIgnoreCase);
                var eventType = isLeaderRole ? "node.leader-pulse" : "node.heartbeat";

                var envelope = new EventEnvelope<HeartbeatPayload>
                {
                    Topic = "heartbeat",
                    EventType = eventType,
                    Source = nodeId,
                    Payload = new HeartbeatPayload(nodeId, role, ++seq, DateTime.UtcNow)
                };

                var result = await coordinator.PublishAsync(envelope, ct);

                var icon = isLeaderRole ? "★" : "♥";
                var status = result.Success ? "OK" : $"FAIL({result.FailureReason})";
                Console.WriteLine($"[{nodeId}] {icon} {eventType} #{seq} published → {status}");
            }
            catch (OperationCanceledException)
            {
                break;
            }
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
    private static async Task RunEventConsumerAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        var subscription = new SubscriptionDescriptor
        {
            TopicName = "heartbeat",
            GroupPolicy = new ConsumerGroupPolicy { GroupId = $"demo-consumer-{nodeId}" }
        };

        try
        {
            await coordinator.ConsumeAsync<HeartbeatPayload>(
                subscription,
                async (received, _) =>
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
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// Each node produces two topic streams based on role:
    ///   ControllerBroker → orders + payments
    ///   Broker           → sensors + inventory
    ///   Observer         → analytics + user-events
    /// </summary>
    private static async Task RunSampleProducerAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        string role,
        CancellationToken ct)
    {
        var label = role.Equals("ControllerBroker", StringComparison.OrdinalIgnoreCase)
            ? "orders + payments"
            : role.Equals("Broker", StringComparison.OrdinalIgnoreCase)
                ? "sensors + inventory"
                : "analytics + user-events";

        Console.WriteLine($"[{nodeId}] Sample producers → {label}");

        if (role.Equals("ControllerBroker", StringComparison.OrdinalIgnoreCase))
        {
            await Task.WhenAll(
                ProduceOrdersAsync(coordinator, nodeId, ct),
                ProducePaymentsAsync(coordinator, nodeId, ct));
        }
        else if (role.Equals("Broker", StringComparison.OrdinalIgnoreCase))
        {
            await Task.WhenAll(
                ProduceSensorsAsync(coordinator, nodeId, ct),
                ProduceInventoryAsync(coordinator, nodeId, ct));
        }
        else
        {
            await Task.WhenAll(
                ProduceAnalyticsAsync(coordinator, nodeId, ct),
                ProduceUserEventsAsync(coordinator, nodeId, ct));
        }
    }

    private static async Task ProduceOrdersAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        var rng = new Random(42);
        var customers = new (string Id, string Name, string Country)[]
        {
            ("CUST-0042", "Acme Corp", "US"),
            ("CUST-0117", "Globex Solutions", "GB"),
            ("CUST-0233", "Initech LLC", "DE"),
            ("CUST-0471", "Wayne Enterprises", "US"),
            ("CUST-0598", "Umbrella GmbH", "CH"),
            ("CUST-0703", "Dunder Mifflin", "US"),
            ("CUST-0812", "Stark Industries", "US"),
            ("CUST-0934", "Prestige Worldwide", "AU"),
        };
        var products = new (string Sku, string Name, decimal Price)[]
        {
            ("SKU-BEEP-001", "Beep Core License", 99.00m),
            ("SKU-BEEP-002", "StreamKit Enterprise", 499.00m),
            ("SKU-BEEP-003", "DataSync Pro (Annual)", 299.00m),
            ("SKU-BEEP-004", "EventBus Connector", 149.00m),
            ("SKU-BEEP-005", "Analytics Dashboard", 199.00m),
            ("SKU-BEEP-006", "Schema Registry Add-on", 79.00m),
            ("SKU-BEEP-007", "Geo-Replication Module", 349.00m),
            ("SKU-BEEP-008", "Support SLA – Premium", 599.00m),
        };
        var methods = new[] { "VISA", "MASTERCARD", "AMEX", "WIRE", "PAYPAL", "STRIPE" };
        var statuses = new[] { "pending", "confirmed", "processing", "shipped", "delivered" };
        var seq = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(BusinessHoursDelay(rng, baseSeconds: 4, peakSeconds: 1), ct);

                var qty = rng.Next(1, 5);
                var (sku, productName, unitPrice) = products[rng.Next(products.Length)];
                var (customerId, customerName, country) = customers[rng.Next(customers.Length)];
                var total = Math.Round(unitPrice * qty * (decimal)(0.9 + rng.NextDouble() * 0.2), 2);

                var order = new OrderPayload(
                    OrderId: $"ORD-{++seq:D6}",
                    CustomerId: customerId,
                    CustomerName: customerName,
                    Sku: sku,
                    Product: productName,
                    Quantity: qty,
                    UnitPrice: unitPrice,
                    TotalAmount: total,
                    Currency: country == "DE" || country == "CH" ? "EUR" : country == "GB" ? "GBP" : country == "AU" ? "AUD" : "USD",
                    PaymentMethod: methods[rng.Next(methods.Length)],
                    Status: statuses[rng.Next(statuses.Length)],
                    Region: country == "US" ? "us-east-1" : country is "DE" or "CH" or "GB" ? "eu-west-1" : "ap-southeast-1",
                    OrderedAt: DateTime.UtcNow);

                var result = await coordinator.PublishAsync(new EventEnvelope<OrderPayload>
                {
                    Topic = "orders",
                    EventType = "order.placed",
                    Source = nodeId,
                    Payload = order
                }, ct);

                var icon = order.TotalAmount > 400 ? "💰" : "🛒";
                Console.WriteLine(
                    $"[{nodeId}] {icon} ORDER  {order.OrderId} | {order.Product,-28}" +
                    $" | {order.Currency} {order.TotalAmount,9:F2} ×{qty}" +
                    $" | {order.Status,-11} | {order.PaymentMethod,-12}" +
                    $" | {(result.Success ? "✓" : $"✗ {result.FailureReason}")}");
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[{nodeId}] Order producer error: {ex.Message}");
            }
        }
    }

    private static async Task ProduceSensorsAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        var rng = new Random(nodeId.GetHashCode());
        var sensors = new (string Id, string Rack, string Location, string DeviceType)[]
        {
            ("THERM-A1-R01", "rack-01", "DC-Virginia-A", "server-room"),
            ("THERM-A2-R01", "rack-01", "DC-Virginia-A", "server-room"),
            ("THERM-B1-R02", "rack-02", "DC-Ohio-B", "cooling-zone"),
            ("THERM-C1-R01", "rack-01", "DC-Dublin-C", "edge-switch"),
            ("THERM-D1-E01", "edge-01", "Edge-Seattle", "iot-gateway"),
            ("THERM-D2-E02", "edge-02", "Edge-London", "iot-gateway"),
        };
        var seq = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), ct);

                var (sensorId, rack, location, deviceType) = sensors[rng.Next(sensors.Length)];
                var isAnomaly = rng.Next(100) < 5;
                var temp = isAnomaly
                    ? Math.Round(37.0 + rng.NextDouble() * 12, 1)
                    : Math.Round(18.0 + rng.NextDouble() * 14, 1);
                var humidity = Math.Round(30.0 + rng.NextDouble() * 45, 1);
                var voltage = Math.Round(220.0 + (rng.NextDouble() - 0.5) * 10, 2);

                var reading = new SensorPayload(
                    SensorId: $"{sensorId}-{++seq:D5}",
                    DeviceType: deviceType,
                    Location: location,
                    Rack: rack,
                    Temperature: temp,
                    Humidity: humidity,
                    VoltageV: voltage,
                    IsAnomaly: isAnomaly,
                    ReadingAt: DateTime.UtcNow);

                var result = await coordinator.PublishAsync(new EventEnvelope<SensorPayload>
                {
                    Topic = "sensors",
                    EventType = isAnomaly ? "sensor.anomaly" : "sensor.reading",
                    Source = nodeId,
                    Payload = reading
                }, ct);

                var tag = isAnomaly ? " ‼ ANOMALY" : temp > 30 ? " ⚠ WARM" : string.Empty;
                Console.WriteLine(
                    $"[{nodeId}] 🌡 SENSOR {reading.SensorId,-22} | {location,-16}" +
                    $" | rack={rack} | T={temp,5:F1}°C H={humidity,4:F1}% V={voltage,6:F1}V{tag}" +
                    $" | {(result.Success ? "✓" : $"✗ {result.FailureReason}")}");
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[{nodeId}] Sensor producer error: {ex.Message}");
            }
        }
    }

    private static async Task ProduceAnalyticsAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        var rng = new Random(nodeId.GetHashCode());
        var pages = new (string Path, string Section)[]
        {
            ("/", "homepage"),
            ("/pricing", "pricing"),
            ("/docs/quickstart", "docs"),
            ("/docs/api", "docs"),
            ("/products/stream-kit", "product"),
            ("/products/analytics-dash", "product"),
            ("/blog/real-time-analytics", "blog"),
            ("/blog/kafka-vs-beep", "blog"),
            ("/checkout", "funnel"),
            ("/signup", "funnel"),
        };
        var browsers = new[] { "Chrome/120", "Firefox/121", "Edge/119", "Safari/17", "Chrome/119" };
        var devices = new[] { "desktop", "desktop", "desktop", "mobile", "tablet" };
        var sources = new[] { "organic", "paid_search", "email", "direct", "referral", "social" };
        var seq = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(BusinessHoursDelay(rng, baseSeconds: 3, peakSeconds: 1), ct);

                var (path, section) = pages[rng.Next(pages.Length)];
                var device = devices[rng.Next(devices.Length)];
                var browser = browsers[rng.Next(browsers.Length)];
                var source = sources[rng.Next(sources.Length)];
                var duration = device == "mobile" ? rng.Next(300, 8000) : rng.Next(600, 18000);

                var view = new PageViewPayload(
                    PagePath: path,
                    Section: section,
                    UserId: rng.Next(100) < 70 ? $"USR-{rng.Next(1, 5000):D5}" : "anonymous",
                    Browser: browser,
                    Device: device,
                    TrafficSource: source,
                    DurationMs: duration,
                    IsConversion: path == "/checkout" && rng.Next(100) < 30,
                    ViewedAt: DateTime.UtcNow);
                seq++;

                var result = await coordinator.PublishAsync(new EventEnvelope<PageViewPayload>
                {
                    Topic = "analytics",
                    EventType = view.IsConversion ? "checkout.completed" : "page.viewed",
                    Source = nodeId,
                    Payload = view
                }, ct);

                var conversion = view.IsConversion ? " 🏆 CONVERSION" : string.Empty;
                Console.WriteLine(
                    $"[{nodeId}] 📊 ANALYT {view.PagePath,-28} | {view.Browser,-12}" +
                    $" | {view.Device,-8} | {view.TrafficSource,-8} | {duration,6}ms" +
                    $" | {view.UserId,-14}{conversion}" +
                    $" | {(result.Success ? "✓" : $"✗ {result.FailureReason}")}");
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[{nodeId}] Analytics producer error: {ex.Message}");
            }
        }
    }

    private static async Task RunOrderConsumerAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        var sub = new SubscriptionDescriptor
        {
            TopicName = "orders",
            GroupPolicy = new ConsumerGroupPolicy { GroupId = $"order-processor-v1-{nodeId}" }
        };

        try
        {
            await coordinator.ConsumeAsync<OrderPayload>(sub, async (received, _) =>
            {
                var order = received.Envelope.Payload;
                Console.WriteLine(
                    $"[{nodeId}] < ORDER  {order.OrderId} | {order.Product,-28}" +
                    $" | {order.Currency} {order.TotalAmount,9:F2} | {order.Status,-11} | {order.PaymentMethod,-12}" +
                    $" | via {received.Envelope.Source}");
                return EventProcessingResult.Success(
                    received.Envelope.EventId,
                    received.Envelope.Topic,
                    TimeSpan.Zero);
            }, cancellationToken: ct);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task RunSensorConsumerAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        var sub = new SubscriptionDescriptor
        {
            TopicName = "sensors",
            GroupPolicy = new ConsumerGroupPolicy { GroupId = $"sensor-monitor-v1-{nodeId}" }
        };

        try
        {
            await coordinator.ConsumeAsync<SensorPayload>(sub, async (received, _) =>
            {
                var sensor = received.Envelope.Payload;
                var alert = sensor.IsAnomaly ? " *** ANOMALY ALERT ***" : sensor.Temperature > 30 ? " (warm)" : string.Empty;
                Console.WriteLine(
                    $"[{nodeId}] < SENSOR {sensor.SensorId,-22}" +
                    $" | T={sensor.Temperature:F1}°C H={sensor.Humidity:F1}% V={sensor.VoltageV:F1}V" +
                    $" | {sensor.Location} | via {received.Envelope.Source}{alert}");
                return EventProcessingResult.Success(
                    received.Envelope.EventId,
                    received.Envelope.Topic,
                    TimeSpan.Zero);
            }, cancellationToken: ct);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task RunAnalyticsConsumerAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        var sub = new SubscriptionDescriptor
        {
            TopicName = "analytics",
            GroupPolicy = new ConsumerGroupPolicy { GroupId = $"analytics-reader-v1-{nodeId}" }
        };

        try
        {
            await coordinator.ConsumeAsync<PageViewPayload>(sub, async (received, _) =>
            {
                var view = received.Envelope.Payload;
                var conversion = view.IsConversion ? " [CONVERSION]" : string.Empty;
                Console.WriteLine(
                    $"[{nodeId}] < ANALYT {view.PagePath,-28}" +
                    $" | {view.Browser,-12} | {view.Device,-8} | {view.DurationMs,6}ms" +
                    $" | {view.UserId,-14} | via {received.Envelope.Source}{conversion}");
                return EventProcessingResult.Success(
                    received.Envelope.EventId,
                    received.Envelope.Topic,
                    TimeSpan.Zero);
            }, cancellationToken: ct);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task RunPaymentConsumerAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        var sub = new SubscriptionDescriptor
        {
            TopicName = "payments",
            GroupPolicy = new ConsumerGroupPolicy { GroupId = $"payment-ledger-v1-{nodeId}" }
        };

        try
        {
            await coordinator.ConsumeAsync<PaymentPayload>(sub, async (received, _) =>
            {
                var payment = received.Envelope.Payload;
                var error = payment.ErrorCode is not null ? $" ERR={payment.ErrorCode}" : string.Empty;
                Console.WriteLine(
                    $"[{nodeId}] < PAYMENT {payment.PaymentId} | {payment.Gateway,-11}" +
                    $" | {payment.Currency} {payment.Amount,9:F2} | {payment.Status,-13}" +
                    $" | via {received.Envelope.Source}{error}");
                return EventProcessingResult.Success(
                    received.Envelope.EventId,
                    received.Envelope.Topic,
                    TimeSpan.Zero);
            }, cancellationToken: ct);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task RunInventoryConsumerAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        var sub = new SubscriptionDescriptor
        {
            TopicName = "inventory",
            GroupPolicy = new ConsumerGroupPolicy { GroupId = $"inventory-sync-v1-{nodeId}" }
        };

        try
        {
            await coordinator.ConsumeAsync<InventoryPayload>(sub, async (received, _) =>
            {
                var inventory = received.Envelope.Payload;
                var delta = inventory.QuantityDelta >= 0 ? $"+{inventory.QuantityDelta}" : $"{inventory.QuantityDelta}";
                Console.WriteLine(
                    $"[{nodeId}] < INVENT {inventory.EventId} | {inventory.Sku,-14} | {inventory.Warehouse,-12}" +
                    $" | {inventory.Action,-11} | qty {delta,4} → stock={inventory.NewStock,5}" +
                    $" | via {received.Envelope.Source}");
                return EventProcessingResult.Success(
                    received.Envelope.EventId,
                    received.Envelope.Topic,
                    TimeSpan.Zero);
            }, cancellationToken: ct);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task RunUserEventConsumerAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        var sub = new SubscriptionDescriptor
        {
            TopicName = "user-events",
            GroupPolicy = new ConsumerGroupPolicy { GroupId = $"audit-log-v1-{nodeId}" }
        };

        try
        {
            await coordinator.ConsumeAsync<UserEventPayload>(sub, async (received, _) =>
            {
                var userEvent = received.Envelope.Payload;
                Console.WriteLine(
                    $"[{nodeId}] < USREVT {userEvent.EventId} | {userEvent.UserId,-12}" +
                    $" | {userEvent.Action,-18} | plan={userEvent.Plan,-13} | {userEvent.Region,-13}" +
                    $" | via {received.Envelope.Source}");
                return EventProcessingResult.Success(
                    received.Envelope.EventId,
                    received.Envelope.Topic,
                    TimeSpan.Zero);
            }, cancellationToken: ct);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task ProducePaymentsAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        var rng = new Random(nodeId.GetHashCode() + 1);
        var gateways = new[] { "stripe", "paypal", "adyen", "braintree", "worldpay" };
        var allStatuses = new[] { "authorized", "captured", "declined", "refunded", "chargebacked" };
        var seq = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2.5 + rng.NextDouble() * 3), ct);

                var amount = Math.Round(rng.NextDouble() * 980 + 20, 2);
                var gateway = gateways[rng.Next(gateways.Length)];
                var status = rng.Next(100) < 85 ? "authorized" : allStatuses[rng.Next(2, allStatuses.Length)];

                var payment = new PaymentPayload(
                    PaymentId: $"PAY-{++seq:D7}",
                    OrderRef: $"ORD-{rng.Next(1, seq + 1):D6}",
                    Amount: (decimal)amount,
                    Currency: "USD",
                    Gateway: gateway,
                    Status: status,
                    ErrorCode: status == "declined" ? $"ERR-{rng.Next(1000):D4}" : null,
                    ProcessedAt: DateTime.UtcNow);

                var result = await coordinator.PublishAsync(new EventEnvelope<PaymentPayload>
                {
                    Topic = "payments",
                    EventType = $"payment.{status}",
                    Source = nodeId,
                    Payload = payment
                }, ct);

                var icon = status == "authorized" ? "✅" : status == "declined" ? "❌" : "🔄";
                Console.WriteLine(
                    $"[{nodeId}] {icon} PAYMENT {payment.PaymentId} | {gateway,-11}" +
                    $" | USD {payment.Amount,9:F2} | {status,-13}" +
                    $" | {(payment.ErrorCode ?? "-"),-20}" +
                    $" | {(result.Success ? "✓" : $"✗ {result.FailureReason}")}");

                if (status == "declined")
                {
                    await coordinator.PublishAsync(new EventEnvelope<PaymentPayload>
                    {
                        Topic = "payments.dlq",
                        EventType = "payment.failed",
                        Source = nodeId,
                        Payload = payment
                    }, ct).ConfigureAwait(false);
                    Console.WriteLine($"[{nodeId}]   → DLQ  payments.dlq ← {payment.PaymentId} (declined)");
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[{nodeId}] Payment producer error: {ex.Message}");
            }
        }
    }

    private static async Task ProduceInventoryAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        var rng = new Random(nodeId.GetHashCode() + 2);
        var skus = new[]
        {
            "SKU-BEEP-001",
            "SKU-BEEP-002",
            "SKU-BEEP-003",
            "SKU-BEEP-004",
            "SKU-BEEP-005",
            "SKU-BEEP-006",
            "SKU-BEEP-007",
            "SKU-BEEP-008"
        };
        var warehouses = new[] { "WH-US-EAST", "WH-EU-WEST", "WH-AP-SOUTH" };
        var actions = new[] { "reserved", "fulfilled", "restocked", "returned", "adjusted" };
        var seq = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3.5 + rng.NextDouble() * 3), ct);

                var sku = skus[rng.Next(skus.Length)];
                var action = actions[rng.Next(actions.Length)];
                var delta = action is "fulfilled" or "reserved" ? -rng.Next(1, 10) : rng.Next(1, 50);

                var inventory = new InventoryPayload(
                    EventId: $"INV-{++seq:D6}",
                    Sku: sku,
                    Warehouse: warehouses[rng.Next(warehouses.Length)],
                    Action: action,
                    QuantityDelta: delta,
                    NewStock: Math.Max(0, 100 + rng.Next(-50, 200) + delta),
                    OccurredAt: DateTime.UtcNow);

                var result = await coordinator.PublishAsync(new EventEnvelope<InventoryPayload>
                {
                    Topic = "inventory",
                    EventType = $"inventory.{action}",
                    Source = nodeId,
                    Payload = inventory
                }, ct);

                var arrow = delta >= 0 ? "+" : string.Empty;
                Console.WriteLine(
                    $"[{nodeId}] 📦 INVENT {inventory.EventId} | {sku,-14} | {inventory.Warehouse,-12}" +
                    $" | {action,-11} | qty {arrow}{delta} → stock={inventory.NewStock}" +
                    $" | {(result.Success ? "✓" : $"✗ {result.FailureReason}")}");
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[{nodeId}] Inventory producer error: {ex.Message}");
            }
        }
    }

    private static async Task ProduceUserEventsAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken ct)
    {
        var rng = new Random(nodeId.GetHashCode() + 3);
        var actions = new[]
        {
            "login",
            "logout",
            "signup",
            "profile_update",
            "password_reset",
            "mfa_enabled",
            "api_key_created",
            "plan_upgraded"
        };
        var plans = new[] { "free", "starter", "professional", "enterprise" };
        var regions = new[] { "us-east-1", "eu-west-1", "ap-southeast-1" };
        var seq = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2 + rng.NextDouble() * 4), ct);

                var action = actions[rng.Next(actions.Length)];
                var userEvent = new UserEventPayload(
                    EventId: $"UEV-{++seq:D6}",
                    UserId: $"USR-{rng.Next(1, 5000):D5}",
                    Action: action,
                    Plan: plans[rng.Next(plans.Length)],
                    Region: regions[rng.Next(regions.Length)],
                    UserAgent: $"BeepClient/3.{rng.Next(0, 5)}",
                    OccurredAt: DateTime.UtcNow);

                var result = await coordinator.PublishAsync(new EventEnvelope<UserEventPayload>
                {
                    Topic = "user-events",
                    EventType = $"user.{action.Replace('_', '.')}",
                    Source = nodeId,
                    Payload = userEvent
                }, ct);

                var icon = action is "signup" or "plan_upgraded" ? "🆕" : action == "login" ? "👤" : "🔧";
                Console.WriteLine(
                    $"[{nodeId}] {icon} USREVT {userEvent.EventId} | {userEvent.UserId,-12}" +
                    $" | {action,-18} | plan={userEvent.Plan,-13} | {userEvent.Region,-13}" +
                    $" | {(result.Success ? "✓" : $"✗ {result.FailureReason}")}");
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[{nodeId}] UserEvents producer error: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Simulates business-hours traffic burst: shorter delay 08:00–18:00, longer at night.
    /// </summary>
    private static TimeSpan BusinessHoursDelay(Random rng, double baseSeconds, double peakSeconds)
    {
        var hour = DateTime.Now.Hour;
        var isPeak = hour >= 8 && hour < 18;
        var seconds = isPeak
            ? peakSeconds + rng.NextDouble() * peakSeconds
            : baseSeconds + rng.NextDouble() * baseSeconds * 2;
        return TimeSpan.FromSeconds(seconds);
    }
}