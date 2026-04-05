// ============================================================================
// Example: Telemetry — OpenTelemetry Counters, Histograms, and Tracing
// ============================================================================
// Demonstrates the built-in telemetry instrumentation surface using .NET
// System.Diagnostics.Metrics and System.Diagnostics.ActivitySource.
//
// Key classes: StreamTelemetryInstrumentation, EnableTelemetry(),
//              IConsumerLagMonitor
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class TelemetryExample
    {
        public static async Task RunAsync(EventStreamingCoordinator coordinator)
        {
            // ── 1. Register the lag monitor for observable gauge ───────────────
            Console.WriteLine("=== Registering Telemetry ===");

            // In production, use an IConsumerLagMonitor backed by broker queries.
            // For this demo, we pass null to show the static setup path.
            EventStreamingCoordinator.EnableTelemetry(lagMonitor: null);
            Console.WriteLine("  EnableTelemetry() called — lag gauge registered (no-op without lag monitor).\n");

            // ── 2. Instrument publish operations ──────────────────────────────
            Console.WriteLine("=== Simulating Instrumented Publish ===");

            // Start an activity (distributed trace span)
            using (var publishActivity = StreamTelemetryInstrumentation.Source.StartActivity(
                "publish-order", ActivityKind.Producer))
            {
                publishActivity?.SetTag("messaging.system", "beep");
                publishActivity?.SetTag("messaging.destination", "orders.order.placed.v1");

                var sw = Stopwatch.StartNew();

                // Simulated publish
                await Task.Delay(10);

                sw.Stop();

                // Record metrics
                StreamTelemetryInstrumentation.MessagesPublished.Add(1,
                    new KeyValuePair<string, object?>("topic", "orders.order.placed.v1"));

                StreamTelemetryInstrumentation.PublishLatency.Record(sw.Elapsed.TotalMilliseconds,
                    new KeyValuePair<string, object?>("topic", "orders.order.placed.v1"));

                Console.WriteLine($"  Published 1 message, latency: {sw.Elapsed.TotalMilliseconds:F1}ms");
                Console.WriteLine($"  TraceId: {publishActivity?.TraceId}");
            }

            // ── 3. Instrument consume operations ─────────────────────────────
            Console.WriteLine("\n=== Simulating Instrumented Consume ===");

            for (int i = 0; i < 3; i++)
            {
                using var consumeActivity = StreamTelemetryInstrumentation.Source.StartActivity(
                    "consume-order", ActivityKind.Consumer);
                consumeActivity?.SetTag("messaging.system", "beep");
                consumeActivity?.SetTag("messaging.consumer_id", "order-processor");

                var handlerSw = Stopwatch.StartNew();

                // Simulated handler work
                await Task.Delay(5 + i * 3);

                handlerSw.Stop();

                // Record handler duration
                StreamTelemetryInstrumentation.HandlerDuration.Record(handlerSw.Elapsed.TotalMilliseconds,
                    new KeyValuePair<string, object?>("topic", "orders.order.placed.v1"),
                    new KeyValuePair<string, object?>("consumer_group", "order-processor"));

                StreamTelemetryInstrumentation.MessagesConsumed.Add(1,
                    new KeyValuePair<string, object?>("topic", "orders.order.placed.v1"));

                Console.WriteLine($"  Consumed message {i}: handler took {handlerSw.Elapsed.TotalMilliseconds:F1}ms");
            }

            // ── 4. Simulate failure and DLQ metrics ──────────────────────────
            Console.WriteLine("\n=== Simulating Failure Metrics ===");

            StreamTelemetryInstrumentation.MessagesFailed.Add(1,
                new KeyValuePair<string, object?>("topic", "orders.order.placed.v1"),
                new KeyValuePair<string, object?>("reason", "deserialization_error"));

            StreamTelemetryInstrumentation.MessagesRetried.Add(2,
                new KeyValuePair<string, object?>("topic", "orders.order.placed.v1"));

            StreamTelemetryInstrumentation.MessagesDeadLettered.Add(1,
                new KeyValuePair<string, object?>("topic", "orders.order.placed.v1"));

            Console.WriteLine("  Recorded: 1 failed, 2 retried, 1 dead-lettered");

            // ── 5. Show how to listen with MeterListener (no OTel SDK needed) ─
            Console.WriteLine("\n=== Local MeterListener (development mode) ===");

            using var listener = new MeterListener();
            listener.InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == StreamTelemetryInstrumentation.MeterName)
                {
                    Console.WriteLine($"  Instrument discovered: {instrument.Name} ({instrument.Unit})");
                    meterListener.EnableMeasurementEvents(instrument);
                }
            };
            listener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
            {
                Console.WriteLine($"  Metric: {instrument.Name} = {measurement}");
            });
            listener.SetMeasurementEventCallback<double>((instrument, measurement, tags, state) =>
            {
                Console.WriteLine($"  Metric: {instrument.Name} = {measurement:F2}");
            });
            listener.Start();

            // Trigger a measurement to see the listener fire
            StreamTelemetryInstrumentation.MessagesPublished.Add(1,
                new KeyValuePair<string, object?>("topic", "demo"));
            StreamTelemetryInstrumentation.SchemaValidationFailed.Add(1,
                new KeyValuePair<string, object?>("topic", "demo"));

            Console.WriteLine("\n=== Telemetry Summary ===");
            Console.WriteLine($"  ActivitySource: {StreamTelemetryInstrumentation.ActivitySourceName}");
            Console.WriteLine($"  Meter: {StreamTelemetryInstrumentation.MeterName}");
            Console.WriteLine($"  Version: {StreamTelemetryInstrumentation.Version}");
            Console.WriteLine("  To enable in production, add to OTel builder:");
            Console.WriteLine("    builder.WithTracing(t => t.AddSource(\"TheTechIdea.Beep.Streaming\"));");
            Console.WriteLine("    builder.WithMetrics(m => m.AddMeter(\"beep.streaming\"));");
        }
    }
}
