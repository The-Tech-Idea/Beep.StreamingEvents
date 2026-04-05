// ============================================================================
// Example: Consumer Group from Config
// ============================================================================
// Demonstrates loading consumer group configuration from a .properties file,
// including subscription descriptor and retry policy, then consuming events.
//
// Config files: consumer-fulfillment.properties, retry.properties
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public record OrderShipped(string OrderId, string TrackingNumber, DateTime ShippedAt);

    public static class ConsumerGroupExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Load consumer subscription from config ─────────────────────
            var consumerConfig = BeepStreamConfigFile.Load("consumer-fulfillment.properties");
            var subscription = consumerConfig.ToSubscriptionDescriptor();

            Console.WriteLine("Consumer group loaded:");
            Console.WriteLine($"  Topic:           {subscription.TopicName}");
            Console.WriteLine($"  Group ID:        {subscription.GroupPolicy.GroupId}");
            Console.WriteLine($"  Max Concurrency: {subscription.GroupPolicy.MaxConcurrency}");
            Console.WriteLine($"  Ordering:        {subscription.GroupPolicy.PreserveOrdering}");
            Console.WriteLine($"  Delivery:        {subscription.DeliverySemantics}");
            Console.WriteLine($"  Ack Strategy:    {subscription.AckStrategy}");
            Console.WriteLine($"  Auto Commit:     {subscription.GroupPolicy.AutoCommit}");
            Console.WriteLine($"  Drain Timeout:   {subscription.GroupPolicy.ShutdownDrainTimeout}");

            // ── 2. Load retry policy from separate config ─────────────────────
            var retryConfig = BeepStreamConfigFile.Load("retry.properties");
            var retryPolicy = retryConfig.ToRetryPolicy();

            Console.WriteLine("\nRetry policy loaded:");
            Console.WriteLine($"  Max Attempts:    {retryPolicy.MaxAttempts}");
            Console.WriteLine($"  Base Delay:      {retryPolicy.BaseDelay}");
            Console.WriteLine($"  Max Delay:       {retryPolicy.MaxDelay}");
            Console.WriteLine($"  Backoff Mode:    {retryPolicy.BackoffMode}");
            Console.WriteLine($"  Dead Letter:     {retryPolicy.SendToDeadLetterOnExhaustion}");
            Console.WriteLine($"  Non-Retryable:   [{string.Join(", ", retryPolicy.NonRetryableExceptions)}]");

            // ── 3. Start a node and consume ───────────────────────────────────
            await using var node = BeepStreaming.CreateInMemory("consumer-demo");
            var coordinator = ((BeepStreamingNode)node).Coordinator;
            await node.StartAsync();

            // First, publish some test events
            for (int i = 0; i < 5; i++)
            {
                await coordinator.PublishAsync(new EventEnvelope<OrderShipped>
                {
                    EventType = "ecommerce.order.OrderShipped",
                    Topic = subscription.TopicName,
                    PartitionKey = $"ORD-{i:D3}",
                    Payload = new OrderShipped(
                        $"ORD-{i:D3}",
                        $"TRACK-{Guid.NewGuid():N}"[..16],
                        DateTime.UtcNow)
                });
            }

            Console.WriteLine($"\nPublished 5 events to '{subscription.TopicName}'");
            Console.WriteLine("Starting consumer...\n");

            // Consume with the loaded subscription + retry policy
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            await coordinator.ConsumeAsync<OrderShipped>(
                subscription,
                async (received, ct) =>
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var shipment = received.Envelope.Payload;
                    Console.WriteLine($"  Fulfilled: OrderId={shipment.OrderId}, " +
                                      $"Tracking={shipment.TrackingNumber}");
                    sw.Stop();
                    return EventProcessingResult.Success(
                        received.Envelope.EventId,
                        received.Envelope.Topic,
                        sw.Elapsed);
                },
                retryPolicy,
                cts.Token);

            await node.StopAsync();
            Console.WriteLine("\nConsumer example complete.");
        }
    }
}
