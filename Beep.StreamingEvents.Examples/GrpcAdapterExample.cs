// ============================================================================
// Beep Streaming — gRPC Broker Adapter Example
// ============================================================================
// Demonstrates using GrpcStreamAdapter for cross-process streaming over gRPC.
// Pair with: grpc-adapter.properties
//
// Prerequisites:
//   - A remote Beep Streaming gRPC server running on the configured endpoint.
//   - Or use InMemoryBrokerAdapter as a stand-in for local testing.

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Examples
{
    public static class GrpcAdapterExample
    {
        /// <summary>
        /// Shows how to configure and use the gRPC broker adapter
        /// for publishing and subscribing across process boundaries.
        /// </summary>
        public static async Task RunAsync(CancellationToken ct = default)
        {
            Console.WriteLine("=== gRPC Broker Adapter Example ===\n");

            // ── 1. Configure gRPC transport ───────────────────────────────────
            // DefaultGrpcStreamConfig provides TLS, keepalive, retry, and deadline.
            var grpcConfig = new DefaultGrpcStreamConfig(
                consumerGroup: "fulfillment-svc",
                useTls: false,                           // set true in production
                keepAliveInterval: TimeSpan.FromSeconds(30),
                keepAliveTimeout: TimeSpan.FromSeconds(10),
                deadline: TimeSpan.FromSeconds(30));

            Console.WriteLine($"  Consumer group : {grpcConfig.GetConsumerGroup()}");

            // ── 2. Create channel pool (manages gRPC channels with health checks) ─
            var channelPool = new DefaultGrpcChannelPool(grpcConfig);

            // ── 3. Create the gRPC adapter ────────────────────────────────────
            var serverAddress = new Uri("https://localhost:5001");
            var adapter = new GrpcStreamAdapter(serverAddress, channelPool);

            Console.WriteLine($"  Broker type    : {adapter.BrokerType}");
            Console.WriteLine($"  Server address : {serverAddress}\n");

            // ── 4. Connect ────────────────────────────────────────────────────
            await adapter.ConnectAsync(ct);
            Console.WriteLine("  Connected to gRPC endpoint.");

            // ── 5. Ensure topic exists ────────────────────────────────────────
            var topic = new TopicDescriptor
            {
                TopicName = "orders.placed",
                PartitionCount = 3,
                ReplicationFactor = 1,
                RetentionPolicy = "7d"
            };

            await adapter.EnsureTopicAsync(topic, ct);
            Console.WriteLine($"  Topic ensured  : {topic.ResolvedTopicName}");

            // ── 6. Subscribe (background) ─────────────────────────────────────
            using var subCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var received = new List<string>();

            var consumeTask = Task.Run(async () =>
            {
                var request = new BrokerSubscribeRequest
                {
                    Topic = "orders.placed",
                    ConsumerGroupId = "fulfillment-svc",
                    AutoCommit = true
                };

                await foreach (var msg in adapter.SubscribeAsync(request, subCts.Token))
                {
                    var body = Encoding.UTF8.GetString(msg.PayloadBytes);
                    received.Add(body);
                    Console.WriteLine($"  [consumer] {msg.EventId}: {body}");

                    // Ack the message
                    await adapter.AckAsync(new BrokerAckRequest
                    {
                        Topic = msg.Topic,
                        Partition = msg.Partition,
                        Offset = msg.Offset,
                        AckHandle = msg.AckHandle
                    }, subCts.Token);
                }
            }, subCts.Token);

            // ── 7. Publish some events ────────────────────────────────────────
            await Task.Delay(200, ct); // let subscriber attach

            for (int i = 1; i <= 5; i++)
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(new { OrderId = i, Amount = i * 9.99 });
                var result = await adapter.PublishAsync(new BrokerPublishRequest
                {
                    Topic = "orders.placed",
                    EventId = $"order-{i}",
                    PartitionKey = $"customer-{i % 3}",
                    PayloadBytes = payload,
                    ContentType = "application/json",
                    Headers = new Dictionary<string, string> { ["source"] = "grpc-example" }
                }, ct);

                Console.WriteLine($"  [publisher] Published order-{i}: {result.Success}");
            }

            // ── 8. Wait for consumption and disconnect ────────────────────────
            await Task.Delay(1_000, ct);
            subCts.Cancel();
            try { await consumeTask; } catch (OperationCanceledException) { }

            await adapter.DisconnectAsync(ct);
            await channelPool.ShutdownAsync();

            Console.WriteLine($"\n  Total received : {received.Count} messages");
            Console.WriteLine("=== gRPC Adapter Example Complete ===\n");
        }

        // ── Config-file variant ───────────────────────────────────────────────
        /// <summary>
        /// Same scenario but driven entirely from a .properties file.
        /// </summary>
        public static async Task RunFromConfigAsync(CancellationToken ct = default)
        {
            Console.WriteLine("=== gRPC Adapter (from config) ===\n");

            var config = BeepStreamConfigFile.Load("grpc-adapter.properties");

            Console.WriteLine($"  broker.type              = {config.GetString("broker.type")}");
            Console.WriteLine($"  broker.grpc.server.addr  = {config.GetString("broker.grpc.server.address")}");
            Console.WriteLine($"  broker.grpc.use.tls      = {config.GetString("broker.grpc.use.tls")}");
            Console.WriteLine($"  consumer group           = {config.GetString("broker.grpc.consumer.group")}");

            // In practice, a factory would wire this up:
            var grpcConfig = new DefaultGrpcStreamConfig(
                consumerGroup: config.GetString("broker.grpc.consumer.group", "default"),
                useTls: config.GetBool("broker.grpc.use.tls", false),
                keepAliveInterval: config.GetTimeSpan("broker.grpc.keepalive.interval", TimeSpan.FromSeconds(30)),
                keepAliveTimeout: config.GetTimeSpan("broker.grpc.keepalive.timeout", TimeSpan.FromSeconds(10)),
                deadline: config.GetTimeSpan("broker.grpc.deadline", TimeSpan.FromSeconds(30)));

            var pool = new DefaultGrpcChannelPool(grpcConfig);
            var address = new Uri(config.GetString("broker.grpc.server.address", "https://localhost:5001"));
            var adapter = new GrpcStreamAdapter(address, pool);

            Console.WriteLine($"  Created adapter : {adapter.BrokerType} → {address}");
            Console.WriteLine("=== Config-Driven gRPC Setup Complete ===\n");

            await pool.ShutdownAsync();
        }
    }
}