// ============================================================================
// Example: Topic Replay — Offset-Based and Time-Range
// ============================================================================
// Demonstrates replaying events from a topic with offset-based selection,
// time-range filtering, speed throttling, and event-type exclusion.
//
// Key classes: EventStreamingCoordinator.ReplayAsync<T>, ReplayRequest,
//              ReplayResult, ReplaySpeedMode, EnableReplay()
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public record SensorReading(string DeviceId, double Temperature, DateTimeOffset Timestamp);

    public static class ReplayExample
    {
        public static async Task RunAsync(EventStreamingCoordinator coordinator)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

            // ── 1. Enable replay subsystem ────────────────────────────────────
            coordinator.EnableReplay();
            Console.WriteLine("Replay subsystem enabled.\n");

            // ── 2. Offset-based replay ────────────────────────────────────────
            Console.WriteLine("=== Offset-Based Replay ===");

            var offsetRequest = new ReplayRequest
            {
                Topic = "iot.sensors.temperature.v1",
                ReplayConsumerGroup = "replay-temp-audit",
                StartOffset = 0,
                EndOffset = 99,
                SpeedMode = ReplaySpeedMode.Maximum,
                CommitOnReplay = false
            };

            int offsetCount = 0;
            var offsetResult = await coordinator.ReplayAsync<SensorReading>(
                offsetRequest,
                handler: async (received, ct) =>
                {
                    offsetCount++;
                    if (offsetCount <= 3)
                        Console.WriteLine($"  Offset replay: device={received.Envelope.Payload.DeviceId}, " +
                                          $"temp={received.Envelope.Payload.Temperature:F1}°C");
                },
                cancellationToken: cts.Token);

            Console.WriteLine($"  Replayed {offsetResult.MessagesReplayed} messages, " +
                              $"skipped {offsetResult.MessagesSkipped}, " +
                              $"duration: {(offsetResult.CompletedAt - offsetResult.StartedAt).TotalMilliseconds:F0}ms\n");

            // ── 3. Time-range replay ──────────────────────────────────────────
            Console.WriteLine("=== Time-Range Replay ===");

            var timeRequest = new ReplayRequest
            {
                Topic = "iot.sensors.temperature.v1",
                ReplayConsumerGroup = "replay-temp-timerange",
                StartTimestamp = DateTimeOffset.UtcNow.AddHours(-1),
                MaxMessages = 50,
                SpeedMode = ReplaySpeedMode.Throttled,
                SpeedFactor = 5.0  // 5× real-time
            };

            int timeCount = 0;
            var timeResult = await coordinator.ReplayAsync<SensorReading>(
                timeRequest,
                handler: async (received, ct) =>
                {
                    timeCount++;
                    if (timeCount <= 3)
                        Console.WriteLine($"  Time replay: device={received.Envelope.Payload.DeviceId}, " +
                                          $"ts={received.Envelope.Payload.Timestamp:HH:mm:ss}");
                },
                cancellationToken: cts.Token);

            Console.WriteLine($"  Replayed {timeResult.MessagesReplayed} messages at 5× speed\n");

            // ── 4. Replay with event-type exclusion ───────────────────────────
            Console.WriteLine("=== Filtered Replay (Exclude Heartbeats) ===");

            var filteredRequest = new ReplayRequest
            {
                Topic = "iot.sensors.temperature.v1",
                ReplayConsumerGroup = "replay-temp-filtered",
                StartOffset = 0,
                MaxMessages = 200,
                ExcludedEventTypes = new[] { "HeartbeatEvent", "DiagnosticEvent" },
                SpeedMode = ReplaySpeedMode.Maximum
            };

            var filteredResult = await coordinator.ReplayAsync<SensorReading>(
                filteredRequest,
                handler: async (received, ct) =>
                {
                    // Process only actual sensor readings
                    await Task.CompletedTask;
                },
                cancellationToken: cts.Token);

            Console.WriteLine($"  Replayed {filteredResult.MessagesReplayed} messages " +
                              $"(excluded {filteredResult.MessagesSkipped} heartbeat/diagnostic events)");

            // ── 5. Realtime replay (preserving original timing) ───────────────
            Console.WriteLine("\n=== Realtime Replay ===");

            var realtimeRequest = new ReplayRequest
            {
                Topic = "iot.sensors.temperature.v1",
                ReplayConsumerGroup = "replay-temp-realtime",
                StartOffset = 0,
                MaxMessages = 5,
                SpeedMode = ReplaySpeedMode.Realtime,
                CommitOnReplay = false
            };

            var realtimeResult = await coordinator.ReplayAsync<SensorReading>(
                realtimeRequest,
                handler: async (received, ct) =>
                {
                    Console.WriteLine($"  Realtime replay: device={received.Envelope.Payload.DeviceId} " +
                                      $"(delivered at original pace)");
                },
                cancellationToken: cts.Token);

            Console.WriteLine($"\n  Total realtime duration: " +
                              $"{(realtimeResult.CompletedAt - realtimeResult.StartedAt).TotalSeconds:F1}s");

            Console.WriteLine("\nAll replay modes demonstrated.");
        }
    }
}
