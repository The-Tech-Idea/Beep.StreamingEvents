// ============================================================================
// Beep Streaming — Edge Stream Adapter Example
// ============================================================================
// Demonstrates using EdgeStreamAdapter<T> for SignalR-style hub streaming.
// The adapter wraps an EventStreamingCoordinator to provide
// IAsyncEnumerable-based server→client and client→server push.
//
// Use case: real-time browser dashboards, mobile clients, IoT edge devices
// that consume or produce events via a SignalR hub.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Examples
{
    // Sample payload types for the example
    public sealed class SensorReading
    {
        public string DeviceId { get; set; } = "";
        public double Temperature { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }

    public static class EdgeStreamExample
    {
        /// <summary>
        /// Simulates a SignalR hub using EdgeStreamAdapter to push events
        /// to a client and receive events from a client.
        /// </summary>
        public static async Task RunAsync(CancellationToken ct = default)
        {
            Console.WriteLine("=== Edge Stream Adapter Example ===\n");

            // ── 1. Create the streaming coordinator ───────────────────────────
            var brokerAdapter = new InMemoryBrokerAdapter();
            var serializer = new JsonEventSerializer();
            var coordinator = new EventStreamingCoordinator(
                brokerAdapter,
                new BeepStreamRuntimeServices(serializer));

            // ── 2. Start coordinator and ensure topic ─────────────────────────
            await coordinator.StartAsync(ct);

            var topicDescriptor = new TopicDescriptor
            {
                TopicName = "sensor.readings",
                PartitionCount = 1
            };
            coordinator.RegisterTopic(topicDescriptor);
            await coordinator.EnsureTopicAsync("sensor.readings", ct);

            Console.WriteLine("  Coordinator started with topic: sensor.readings");

            // ── 3. Create the Edge adapter ────────────────────────────────────
            var retryPolicy = new StreamRetryPolicy
            {
                MaxAttempts = 3,
                BaseDelay = TimeSpan.FromMilliseconds(500)
            };

            var edgeAdapter = new EdgeStreamAdapter<SensorReading>(
                coordinator,
                defaultConsumerGroup: "dashboard-clients",
                retryPolicy: retryPolicy);

            Console.WriteLine($"  Edge adapter created (consumer group: dashboard-clients)\n");

            // ── 4. Server → Client streaming (hub push) ──────────────────────
            Console.WriteLine("  [Server→Client] Streaming events to client...");

            // Simulate publishing events (as if other producers are sending)
            var publishTask = Task.Run(async () =>
            {
                await Task.Delay(300, ct);
                for (int i = 1; i <= 5; i++)
                {
                    var reading = new SensorReading
                    {
                        DeviceId = $"sensor-{i % 2 + 1}",
                        Temperature = 20.0 + i * 0.5,
                        Timestamp = DateTime.UtcNow
                    };

                    var envelope = new EventEnvelope<SensorReading>
                    {
                        EventType = "SensorReading",
                        Topic = "sensor.readings",
                        Payload = reading,
                        PartitionKey = reading.DeviceId
                    };

                    await coordinator.PublishAsync(envelope, ct);

                    Console.WriteLine($"    [producer] Published: {reading.DeviceId} = {reading.Temperature}°C");
                    await Task.Delay(100, ct);
                }

                // Complete the topic feed to signal end of stream
                brokerAdapter.CompleteTopicFeed("sensor.readings");
            }, ct);

            // Client receives via IAsyncEnumerable<EventEnvelope<SensorReading>>
            int clientReceived = 0;
            using var streamCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            streamCts.CancelAfter(TimeSpan.FromSeconds(5));

            try
            {
                await foreach (var envelope in edgeAdapter.StreamToClientAsync(
                    "sensor.readings", "dashboard-clients", streamCts.Token))
                {
                    clientReceived++;
                    Console.WriteLine($"    [client←] Received: {envelope.Payload.DeviceId}" +
                                      $" = {envelope.Payload.Temperature}°C" +
                                      $" (event: {envelope.EventId})");
                }
            }
            catch (OperationCanceledException) { /* timeout or cancellation */ }

            await publishTask;
            Console.WriteLine($"\n  Client received {clientReceived} events via server push.\n");

            // ── 5. Client → Server streaming (hub upload) ─────────────────────
            Console.WriteLine("  [Client→Server] Client uploading events...");

            // Re-create coordinator for the upload demo
            var uploadBroker = new InMemoryBrokerAdapter();
            var uploadCoordinator = new EventStreamingCoordinator(
                uploadBroker,
                new BeepStreamRuntimeServices(serializer));
            await uploadCoordinator.StartAsync(ct);

            var uploadTopic = new TopicDescriptor
            {
                TopicName = "sensor.uploads",
                PartitionCount = 1
            };
            uploadCoordinator.RegisterTopic(uploadTopic);
            await uploadCoordinator.EnsureTopicAsync("sensor.uploads", ct);

            var uploadAdapter = new EdgeStreamAdapter<SensorReading>(
                uploadCoordinator,
                defaultConsumerGroup: "ingest-svc");

            // Spy on published messages
            int serverReceived = 0;
            uploadBroker.MessagePublished += (_, msg) =>
            {
                serverReceived++;
                Console.WriteLine($"    [server←] Ingested event: {msg.EventId}");
            };

            // Simulate client streaming data to server
            await uploadAdapter.StreamFromClientAsync(
                SimulateClientStream(ct),
                ct);

            Console.WriteLine($"\n  Server ingested {serverReceived} events from client upload.");

            // ── 6. Cleanup ────────────────────────────────────────────────────
            await coordinator.StopAsync(ct);
            await uploadCoordinator.StopAsync(ct);
            brokerAdapter.Dispose();
            uploadBroker.Dispose();

            Console.WriteLine("\n=== Edge Stream Example Complete ===\n");
        }

        /// <summary>Simulates a client sending a stream of sensor readings.</summary>
        private static async IAsyncEnumerable<EventEnvelope<SensorReading>> SimulateClientStream(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            for (int i = 1; i <= 4; i++)
            {
                var reading = new SensorReading
                {
                    DeviceId = $"edge-device-{i}",
                    Temperature = 18.0 + i * 1.5,
                    Timestamp = DateTime.UtcNow
                };

                yield return new EventEnvelope<SensorReading>
                {
                    EventId = Guid.NewGuid().ToString("N"),
                    EventType = "SensorReading",
                    Topic = "sensor.uploads",
                    Payload = reading,
                    PartitionKey = reading.DeviceId
                };

                Console.WriteLine($"    [client→] Sent: {reading.DeviceId} = {reading.Temperature}°C");
                await Task.Delay(150, ct);
            }
        }
    }
}