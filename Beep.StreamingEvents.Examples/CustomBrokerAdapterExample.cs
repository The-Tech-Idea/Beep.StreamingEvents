// ============================================================================
// Beep Streaming — Custom Broker Adapter Example
// ============================================================================
// Demonstrates implementing IBrokerAdapter from scratch to create a
// custom transport (e.g., file-based, Redis Streams, MQTT, etc.).
//
// This example creates a simple "LoggingBrokerAdapter" that wraps any
// inner adapter and logs all operations — a common decorator pattern.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Examples
{
    // ══════════════════════════════════════════════════════════════════════════
    // Step 1: Implement IBrokerAdapter
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// A decorator adapter that logs all broker operations, then delegates
    /// to an inner <see cref="IBrokerAdapter"/>. Useful for debugging,
    /// auditing, or metrics collection.
    /// </summary>
    public sealed class LoggingBrokerAdapter : IBrokerAdapter
    {
        private readonly IBrokerAdapter _inner;
        private readonly Action<string> _log;
        private int _publishCount;
        private int _consumeCount;

        public string BrokerType => $"logging({_inner.BrokerType})";

        public LoggingBrokerAdapter(IBrokerAdapter inner, Action<string>? log = null)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _log = log ?? Console.WriteLine;
        }

        public int PublishCount => _publishCount;
        public int ConsumeCount => _consumeCount;

        public async Task<PublishResult> PublishAsync(
            BrokerPublishRequest request, CancellationToken cancellationToken = default)
        {
            _log($"  [LOG] Publish → {request.Topic} (event={request.EventId}, key={request.PartitionKey})");
            var result = await _inner.PublishAsync(request, cancellationToken);
            Interlocked.Increment(ref _publishCount);
            _log($"  [LOG]   Result: success={result.Success}, id={result.EventId}");
            return result;
        }

        public async Task<IReadOnlyList<PublishResult>> PublishBatchAsync(
            IEnumerable<BrokerPublishRequest> requests, CancellationToken cancellationToken = default)
        {
            _log("  [LOG] PublishBatch starting...");
            var results = await _inner.PublishBatchAsync(requests, cancellationToken);
            Interlocked.Add(ref _publishCount, results.Count);
            _log($"  [LOG] PublishBatch complete: {results.Count} messages");
            return results;
        }

        public async IAsyncEnumerable<BrokerMessage> SubscribeAsync(
            BrokerSubscribeRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            _log($"  [LOG] Subscribe → {request.Topic} (group={request.ConsumerGroupId})");
            await foreach (var msg in _inner.SubscribeAsync(request, cancellationToken))
            {
                Interlocked.Increment(ref _consumeCount);
                _log($"  [LOG]   Received: topic={msg.Topic}, event={msg.EventId}, " +
                     $"partition={msg.Partition}, offset={msg.Offset}");
                yield return msg;
            }
            _log($"  [LOG] Subscribe stream ended for {request.Topic}");
        }

        public Task AckAsync(BrokerAckRequest request, CancellationToken cancellationToken = default)
        {
            _log($"  [LOG] Ack → {request.Topic}[{request.Partition}]@{request.Offset}");
            return _inner.AckAsync(request, cancellationToken);
        }

        public Task NackAsync(BrokerAckRequest request, bool requeue = true, CancellationToken cancellationToken = default)
        {
            _log($"  [LOG] Nack → {request.Topic}[{request.Partition}]@{request.Offset} (requeue={requeue})");
            return _inner.NackAsync(request, requeue, cancellationToken);
        }

        public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default)
        {
            _log($"  [LOG] TopicExists? {topic}");
            return _inner.TopicExistsAsync(topic, cancellationToken);
        }

        public Task EnsureTopicAsync(TopicDescriptor descriptor, CancellationToken cancellationToken = default)
        {
            _log($"  [LOG] EnsureTopic: {descriptor.ResolvedTopicName} ({descriptor.PartitionCount} partitions)");
            return _inner.EnsureTopicAsync(descriptor, cancellationToken);
        }

        public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default)
        {
            _log($"  [LOG] DeleteTopic: {topic}");
            return _inner.DeleteTopicAsync(topic, cancellationToken);
        }

        public Task ConnectAsync(CancellationToken cancellationToken = default)
        {
            _log("  [LOG] Connect");
            return _inner.ConnectAsync(cancellationToken);
        }

        public Task DisconnectAsync(CancellationToken cancellationToken = default)
        {
            _log("  [LOG] Disconnect");
            return _inner.DisconnectAsync(cancellationToken);
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Step 2: Use the custom adapter
    // ══════════════════════════════════════════════════════════════════════════

    public static class CustomBrokerAdapterExample
    {
        /// <summary>
        /// Shows how to implement and compose custom broker adapters.
        /// </summary>
        public static async Task RunAsync(CancellationToken ct = default)
        {
            Console.WriteLine("=== Custom Broker Adapter Example ===\n");

            // ── 1. Create inner adapter ───────────────────────────────────────
            var innerAdapter = new InMemoryBrokerAdapter();

            // ── 2. Wrap with custom logging decorator ─────────────────────────
            var loggingAdapter = new LoggingBrokerAdapter(innerAdapter);
            Console.WriteLine($"  Broker type: {loggingAdapter.BrokerType}\n");

            // ── 3. Use it like any IBrokerAdapter ─────────────────────────────
            await loggingAdapter.ConnectAsync(ct);

            await loggingAdapter.EnsureTopicAsync(new TopicDescriptor
            {
                TopicName = "demo.events",
                PartitionCount = 2
            }, ct);

            // Subscribe
            using var subCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var received = new List<string>();

            var consumeTask = Task.Run(async () =>
            {
                var request = new BrokerSubscribeRequest
                {
                    Topic = "demo.events",
                    ConsumerGroupId = "example-group"
                };

                await foreach (var msg in loggingAdapter.SubscribeAsync(request, subCts.Token))
                {
                    received.Add(Encoding.UTF8.GetString(msg.PayloadBytes));
                    await loggingAdapter.AckAsync(new BrokerAckRequest
                    {
                        Topic = msg.Topic,
                        Partition = msg.Partition,
                        Offset = msg.Offset,
                        AckHandle = msg.AckHandle
                    }, subCts.Token);
                }
            }, subCts.Token);

            await Task.Delay(200, ct);

            // Publish
            for (int i = 0; i < 3; i++)
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(new { Id = i, Name = $"Event-{i}" });
                await loggingAdapter.PublishAsync(new BrokerPublishRequest
                {
                    Topic = "demo.events",
                    EventId = $"evt-{i}",
                    PayloadBytes = payload,
                    ContentType = "application/json"
                }, ct);
            }

            await Task.Delay(500, ct);
            subCts.Cancel();
            try { await consumeTask; } catch (OperationCanceledException) { }

            await loggingAdapter.DisconnectAsync(ct);

            // ── 4. Report metrics from the custom adapter ─────────────────────
            Console.WriteLine($"\n  Adapter metrics:");
            Console.WriteLine($"    Total published : {loggingAdapter.PublishCount}");
            Console.WriteLine($"    Total consumed  : {loggingAdapter.ConsumeCount}");
            Console.WriteLine($"    Messages in sink: {received.Count}");

            // ── 5. Adapter composition (stacking decorators) ──────────────────
            Console.WriteLine("\n  Composing adapters (decorator stack):");
            Console.WriteLine("    InMemory → Logging → CircuitBreaker → TenantAware\n");

            // You can stack multiple decorators:
            var layer1 = new InMemoryBrokerAdapter();
            var layer2 = new LoggingBrokerAdapter(layer1, msg => { /* silent */ });

            // StreamCircuitBreaker wraps the logging adapter with resilience
            var circuitBreaker = new StreamCircuitBreaker(
                layer2,
                new CircuitBreakerOptions
                {
                    FailureThreshold = 3,
                    OpenDuration = TimeSpan.FromSeconds(10)
                });

            Console.WriteLine($"    Final broker type: {circuitBreaker.BrokerType}");
            Console.WriteLine("    Stack: InMemory ← Logging ← CircuitBreaker");

            innerAdapter.Dispose();
            layer1.Dispose();
            circuitBreaker.Dispose();

            Console.WriteLine("\n=== Custom Broker Adapter Example Complete ===\n");
        }
    }
}