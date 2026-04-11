// ============================================================================
// Example: Source & Sink Connectors — ConnectorManager
// ============================================================================
// Demonstrates registering, deploying, and managing source and sink connectors
// using the ConnectorManager. Shows full lifecycle: deploy → pause → resume →
// restart → delete, plus custom connector attributes.
//
// Key classes: ConnectorManager, ISourceConnector, ISinkConnector,
//              ConnectorConfig, ConnectorRecord, ConnectorAttribute
//
// Config file: connector.properties
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Connectors;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    // ── Custom source connector ───────────────────────────────────────────────

    /// <summary>
    /// A demo source connector that generates periodic sensor readings.
    /// </summary>
    [ConnectorAttribute("sensor-source", "Source", Description = "Generates mock sensor data")]
    public sealed class SensorSourceConnector : ISourceConnector
    {
        public string Name { get; private set; } = "sensor-source";
        public string Type => "sensor-source";
        public ConnectorStatus Status { get; private set; }

        private int _polledCount;
        private ConnectorConfig? _config;

        public Task InitializeAsync(ConnectorConfig config, CancellationToken ct)
        {
            _config = config;
            Name = config.ConnectorName;
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken ct) { Status = ConnectorStatus.Running; return Task.CompletedTask; }
        public Task StopAsync(CancellationToken ct) { Status = ConnectorStatus.Stopped; return Task.CompletedTask; }

        public async IAsyncEnumerable<ConnectorRecord> PollAsync(
            [EnumeratorCancellation] CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && _polledCount < 5)
            {
                _polledCount++;
                var reading = $"{{\"sensorId\":\"S-{_polledCount}\",\"temp\":{20.0 + _polledCount * 0.5},\"ts\":\"{DateTimeOffset.UtcNow:O}\"}}";
                yield return new ConnectorRecord
                {
                    Key = $"S-{_polledCount}",
                    Value = Encoding.UTF8.GetBytes(reading),
                    Timestamp = DateTimeOffset.UtcNow,
                    Headers = new Dictionary<string, string> { ["source"] = "sensor-demo" }
                };
                await Task.Delay(200, ct);
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    // ── Custom sink connector ─────────────────────────────────────────────────

    /// <summary>
    /// A demo sink connector that writes records to the console.
    /// </summary>
    [ConnectorAttribute("console-sink", "Sink", Description = "Writes records to console")]
    public sealed class ConsoleSinkConnector : ISinkConnector
    {
        public string Name { get; private set; } = "console-sink";
        public string Type => "console-sink";
        public ConnectorStatus Status { get; private set; }

        public Task InitializeAsync(ConnectorConfig config, CancellationToken ct)
        {
            Name = config.ConnectorName;
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken ct) { Status = ConnectorStatus.Running; return Task.CompletedTask; }
        public Task StopAsync(CancellationToken ct) { Status = ConnectorStatus.Stopped; return Task.CompletedTask; }

        public Task PutAsync(IReadOnlyList<ConnectorRecord> records, CancellationToken ct)
        {
            foreach (var rec in records)
            {
                var payload = Encoding.UTF8.GetString(rec.Value);
                Console.WriteLine($"    [Sink] Key={rec.Key}, Payload={payload}");
            }
            return Task.CompletedTask;
        }

        public Task FlushAsync(CancellationToken ct) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    public static class ConnectorExample
    {
        public static async Task RunAsync(EventStreamingCoordinator coordinator)
        {
            Console.WriteLine("=== Connectors Example ===\n");

            _ = coordinator;

            // ── 1. Create ConnectorManager ────────────────────────────────────
            await using var storageProvider = new InMemoryStorageProvider();
            await storageProvider.InitializeAsync();

            await using var connMgr = new ConnectorManager(storageProvider);
            Console.WriteLine("ConnectorManager created.\n");

            // ── 2. Register connector types ───────────────────────────────────
            Console.WriteLine("--- Register Connector Types ---");
            connMgr.RegisterSourceConnector<SensorSourceConnector>("sensor-source");
            connMgr.RegisterSinkConnector<ConsoleSinkConnector>("console-sink");

            var types = connMgr.GetRegisteredTypes();
            Console.WriteLine($"  Registered types: {string.Join(", ", types.Select(t => $"{t.Name} ({t.Direction})"))}\n");

            // ── 3. Deploy source connector ────────────────────────────────────
            Console.WriteLine("--- Deploy Source Connector ---");
            var sourceConfig = new ConnectorConfig
            {
                ConnectorName = "iot-sensor-source",
                ConnectorClass = "sensor-source",
                Topic = "sensor-readings",
                TasksMax = 1,
                Properties = { ["poll.interval.ms"] = "200" }
            };

            var sourceState = await connMgr.DeployAsync(sourceConfig);
            Console.WriteLine($"  Source deployed: {sourceState.Name}, Status={sourceState.Status}, " +
                              $"Direction={sourceState.Direction}\n");

            // ── 4. Deploy sink connector ──────────────────────────────────────
            Console.WriteLine("--- Deploy Sink Connector ---");
            var sinkConfig = new ConnectorConfig
            {
                ConnectorName = "console-output-sink",
                ConnectorClass = "console-sink",
                Topic = "sensor-readings",
                TasksMax = 1
            };

            var sinkState = await connMgr.DeployAsync(sinkConfig);
            Console.WriteLine($"  Sink deployed: {sinkState.Name}, Status={sinkState.Status}\n");

            // ── 5. List all connectors ────────────────────────────────────────
            Console.WriteLine("--- List Connectors ---");
            foreach (var state in connMgr.ListConnectors())
            {
                Console.WriteLine($"  {state.Name}: Type={state.Type}, Direction={state.Direction}, " +
                                  $"Status={state.Status}, Tasks={state.TaskCount}");
            }

            // ── 6. Lifecycle: pause → resume → restart ───────────────────────
            Console.WriteLine("\n--- Lifecycle Operations ---");

            await connMgr.PauseAsync("iot-sensor-source");
            var paused = connMgr.GetConnectorState("iot-sensor-source");
            Console.WriteLine($"  After pause: {paused?.Status}");

            await connMgr.ResumeAsync("iot-sensor-source");
            var resumed = connMgr.GetConnectorState("iot-sensor-source");
            Console.WriteLine($"  After resume: {resumed?.Status}");

            await connMgr.RestartAsync("iot-sensor-source");
            var restarted = connMgr.GetConnectorState("iot-sensor-source");
            Console.WriteLine($"  After restart: {restarted?.Status}");

            // ── 7. Clean up ───────────────────────────────────────────────────
            Console.WriteLine("\n--- Delete Connectors ---");
            await connMgr.DeleteAsync("iot-sensor-source");
            await connMgr.DeleteAsync("console-output-sink");
            Console.WriteLine($"  Remaining connectors: {connMgr.ListConnectors().Count}");

            Console.WriteLine("\n=== Connectors Example Complete ===");
        }
    }
}
