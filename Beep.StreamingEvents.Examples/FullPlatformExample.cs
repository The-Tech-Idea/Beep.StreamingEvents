// ============================================================================
// Example: Full Platform — End-to-End Storage + Interceptors + Pipeline +
//          Telemetry + Sagas + Replay
// ============================================================================
// Demonstrates wiring up all subsystems together: file-based storage,
// interceptor stack, managed consumers, saga orchestration, replay,
// and telemetry — representing a production-like configuration.
//
// Key integration points: BeepStreaming factory, EventStreamingCoordinator
// extensions, ManagedConsumerBuilder, SagaOrchestrator, StreamSchemaLinter
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    // ── Domain events ─────────────────────────────────────────────────────────

    public record OrderPlacedEvent(string OrderId, string CustomerId, decimal Total);
    public record OrderConfirmedEvent(string OrderId, DateTimeOffset ConfirmedAt);

    // ── Full platform saga state ──────────────────────────────────────────────

    public sealed class FullPlatformSagaState : ISagaState
    {
        public string OrderId { get; set; } = string.Empty;
        public bool Confirmed { get; set; }
    }

    public static class FullPlatformExample
    {
        public static async Task RunAsync()
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

            // ── 1. Create node with file-based storage ────────────────────────
            Console.WriteLine("=== 1. Creating Beep Node with File Storage ===");

            var dataDir = Path.Combine(Path.GetTempPath(), "beep-full-platform", Guid.NewGuid().ToString("N")[..8]);
            var storageConfig = new BeepStreamConfigFile(new Dictionary<string, string>
            {
                ["storage.file.data.dir"] = dataDir,
                ["storage.file.segment.max.bytes"] = "1048576"  // 1 MB segments
            });
            var storageProvider = new FileBasedStorageProvider(storageConfig);

            var options = new BeepStreamingOptions
            {
                InstanceId = "full-platform-demo",
                StorageProvider = storageProvider
            };

            var node = BeepStreaming.CreateWithStorage(storageProvider, options);
            var coordinator = ((BeepStreamingNode)node).Coordinator;
            await coordinator.StartAsync(cts.Token);
            Console.WriteLine($"  Node started: {options.InstanceId}");

            // ── 2. Enable subsystems ──────────────────────────────────────────
            Console.WriteLine("\n=== 2. Enabling Subsystems ===");

            // Replay
            coordinator.EnableReplay();
            Console.WriteLine("  Replay enabled");

            // Outbox
            var outboxStore = new InMemoryOutboxStore();
            coordinator.EnableOutbox(outboxStore, pollInterval: TimeSpan.FromSeconds(2));
            Console.WriteLine("  Outbox enabled (2s poll interval)");

            // Telemetry
            EventStreamingCoordinator.EnableTelemetry();
            Console.WriteLine("  Telemetry enabled");

            // ── 3. Validate topics before use ─────────────────────────────────
            Console.WriteLine("\n=== 3. Validating Topics ===");

            var topicDescriptors = new List<TopicDescriptor>
            {
                new TopicDescriptor
                {
                    Domain = "orders",
                    Aggregate = "order",
                    EventName = "placed",
                    SchemaMajorVersion = 1,
                    PartitionCount = 3,
                    OwnerService = "order-service"
                },
                new TopicDescriptor
                {
                    Domain = "orders",
                    Aggregate = "order",
                    EventName = "confirmed",
                    SchemaMajorVersion = 1,
                    PartitionCount = 3,
                    OwnerService = "confirmation-service"
                }
            };

            var linter = new StreamSchemaLinter();
            var lintResults = coordinator.ValidateTopics(linter, topicDescriptors);
            Console.WriteLine($"  Lint results: {lintResults.Count} findings");
            foreach (var r in lintResults)
                Console.WriteLine($"    [{r.Severity}] {r.Code}: {r.Message}");

            // ── 4. Set up managed consumer ────────────────────────────────────
            Console.WriteLine("\n=== 4. Creating Managed Consumer ===");

            int processedCount = 0;
            var consumer = coordinator.CreateManagedConsumer<OrderPlacedEvent>(
                    "orders.order.placed.v1", "full-platform-processor")
                .WithWorkerPool(maxConcurrency: 2, queueCapacity: 256)
                .WithBackpressure(highWatermark: 200, lowWatermark: 100)
                .WithHandler(async (received, ct) =>
                {
                    Interlocked.Increment(ref processedCount);
                    StreamTelemetryInstrumentation.MessagesConsumed.Add(1,
                        new KeyValuePair<string, object?>("topic", "orders.order.placed.v1"));
                })
                .Build();

            consumer.Start();
            Console.WriteLine("  Managed consumer started (2 workers)");

            // ── 5. Publish messages with telemetry ────────────────────────────
            Console.WriteLine("\n=== 5. Publishing Orders ===");

            for (int i = 0; i < 5; i++)
            {
                using var activity = StreamTelemetryInstrumentation.Source.StartActivity(
                    "publish-order", ActivityKind.Producer);

                var envelope = new EventEnvelope<OrderPlacedEvent>
                {
                    EventType = nameof(OrderPlacedEvent),
                    Topic = "orders.order.placed.v1",
                    CorrelationId = Guid.NewGuid().ToString("N"),
                    Payload = new OrderPlacedEvent($"ORD-{i:D4}", "CUST-001", 49.99m + i)
                };

                await coordinator.PublishAsync(envelope, cts.Token);

                StreamTelemetryInstrumentation.MessagesPublished.Add(1,
                    new KeyValuePair<string, object?>("topic", "orders.order.placed.v1"));
            }

            Console.WriteLine("  Published 5 orders");
            await Task.Delay(500, cts.Token); // let consumer process

            // ── 6. Set up and start a saga ────────────────────────────────────
            Console.WriteLine("\n=== 6. Saga Orchestration ===");

            var sagaSteps = new List<SagaStep<FullPlatformSagaState, object>>
            {
                new SagaStep<FullPlatformSagaState, object>
                {
                    StepName = "ConfirmOrder",
                    ExpectedReplyTopic = "orders.order.confirmed.v1",
                    ExpectedReplyType = typeof(OrderConfirmedEvent).FullName!,
                    TimeoutAfter = TimeSpan.FromSeconds(10),
                    Handle = async (state, evt, ct) =>
                    {
                        var confirmed = (OrderConfirmedEvent)evt;
                        state.Confirmed = true;
                        state.OrderId = confirmed.OrderId;
                        Console.WriteLine($"  [Saga] Order confirmed: {confirmed.OrderId}");
                        return state;
                    }
                }
            };

            var sagaStore = new InMemorySagaStateStore<FullPlatformSagaState>();
            var saga = coordinator.CreateSaga(sagaSteps, sagaStore);

            var sagaId = $"saga-{Guid.NewGuid():N}";
            var corrId = $"corr-{Guid.NewGuid():N}";
            await saga.StartAsync(sagaId, corrId, "orders.order.confirm.v1",
                new OrderPlacedEvent("ORD-SAGA", "CUST-002", 199.99m), cts.Token);
            Console.WriteLine($"  Saga started: {sagaId}");

            // Simulate reply
            await saga.HandleEventAsync(corrId,
                new ReceivedEvent<OrderConfirmedEvent>
                {
                    Envelope = new EventEnvelope<OrderConfirmedEvent>
                    {
                        Payload = new OrderConfirmedEvent("ORD-SAGA", DateTimeOffset.UtcNow),
                        EventType = nameof(OrderConfirmedEvent)
                    },
                    AckContext = new FullPlatformNoOpAck()
                });

            var sagaFinal = await sagaStore.LoadAsync(sagaId, cts.Token);
            Console.WriteLine($"  Saga status: {sagaFinal?.Status}, confirmed: {sagaFinal?.State?.Confirmed}");

            // ── 7. Replay recent events ───────────────────────────────────────
            Console.WriteLine("\n=== 7. Event Replay ===");

            int replayCount = 0;
            var replayResult = await coordinator.ReplayAsync<OrderPlacedEvent>(
                new ReplayRequest
                {
                    Topic = "orders.order.placed.v1",
                    ReplayConsumerGroup = "full-platform-replay",
                    StartOffset = 0,
                    MaxMessages = 10,
                    SpeedMode = ReplaySpeedMode.Maximum
                },
                handler: async (received, ct) =>
                {
                    replayCount++;
                },
                cancellationToken: cts.Token);

            Console.WriteLine($"  Replayed {replayResult.MessagesReplayed} messages " +
                              $"in {(replayResult.CompletedAt - replayResult.StartedAt).TotalMilliseconds:F0}ms");

            // ── 8. Reactive stream tap ────────────────────────────────────────
            Console.WriteLine("\n=== 8. Reactive Stream Tap ===");

            var reactive = coordinator.AsReactive<OrderPlacedEvent>(
                "orders.order.placed.v1", "full-platform-reactive", cts.Token);

            // Just demonstrate creating the stream — no long-running consume here
            Console.WriteLine("  Reactive stream created for 'orders.order.placed.v1'");
            Console.WriteLine("  Operators available: Where, Select, Buffer, Throttle, Merge, Zip, etc.");

            // ── 9. Summary ────────────────────────────────────────────────────
            Console.WriteLine("\n=== Platform Summary ===");
            Console.WriteLine($"  Storage: FileBasedStorageProvider ({dataDir})");
            Console.WriteLine($"  Published: 5 orders");
            Console.WriteLine($"  Consumed: {processedCount} messages");
            Console.WriteLine($"  Replayed: {replayResult.MessagesReplayed} messages");
            Console.WriteLine($"  Saga: {sagaFinal?.Status}");
            Console.WriteLine($"  Topics validated: {topicDescriptors.Count}");
            Console.WriteLine("  Subsystems: Storage + Outbox + Replay + Telemetry + Sagas + Reactive");

            // ── Cleanup ───────────────────────────────────────────────────────
            consumer.Dispose();
            await storageProvider.DisposeAsync();
            Console.WriteLine("\nFull platform example complete.");
        }
    }

    internal sealed class FullPlatformNoOpAck : IAckContext
    {
        public Task AckAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task NackAsync(bool requeue = true, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
