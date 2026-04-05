// ============================================================================
// Example: Stream Functions — Filter, Map, Aggregate, Stateful, Windows
// ============================================================================
// Demonstrates deploying stateless and stateful stream functions using the
// FunctionManager. Covers filter, map, aggregate expressions, and tumbling
// window configurations.
//
// Key classes: FunctionManager, FunctionConfig, WindowConfig, IStatelessFunction,
//              IStatefulFunction, FunctionContext, WindowManager
//
// Config file: stream-function.properties
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Functions;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    // ── Custom stateless function ─────────────────────────────────────────────

    /// <summary>
    /// A stateless function that enriches order events with a processing timestamp.
    /// </summary>
    public sealed class OrderEnrichmentFunction : IStatelessFunction
    {
        public string Name => "order-enrichment";
        public FunctionType Type => FunctionType.Map;
        public FunctionStatus Status { get; private set; }

        private FunctionContext? _context;

        public Task InitializeAsync(FunctionContext context, CancellationToken ct)
        {
            _context = context;
            Status = FunctionStatus.Running;
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken ct) { Status = FunctionStatus.Running; return Task.CompletedTask; }
        public Task StopAsync(CancellationToken ct) { Status = FunctionStatus.Stopped; return Task.CompletedTask; }

        public Task<IReadOnlyList<FunctionOutput>> ProcessAsync(StoredMessage message, CancellationToken ct)
        {
            // Enrich with processing timestamp header
            var output = new FunctionOutput
            {
                Topic = _context?.Config.OutputTopic,
                Value = message.Value,
                Headers = new Dictionary<string, string>(message.Headers ?? new Dictionary<string, string>())
                {
                    ["x-enriched-at"] = DateTimeOffset.UtcNow.ToString("O")
                }
            };

            return Task.FromResult<IReadOnlyList<FunctionOutput>>(new[] { output });
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    // ── Custom stateful function ──────────────────────────────────────────────

    /// <summary>
    /// A stateful function that counts orders per customer.
    /// </summary>
    public sealed class OrderCounterFunction : IStatefulFunction
    {
        public string Name => "order-counter";
        public FunctionType Type => FunctionType.Aggregate;
        public FunctionStatus Status { get; private set; }

        public Task InitializeAsync(FunctionContext context, CancellationToken ct)
        {
            Status = FunctionStatus.Running;
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken ct) { Status = FunctionStatus.Running; return Task.CompletedTask; }
        public Task StopAsync(CancellationToken ct) { Status = FunctionStatus.Stopped; return Task.CompletedTask; }

        public Task<(object? NewState, IReadOnlyList<FunctionOutput> Outputs)> ProcessAsync(
            StoredMessage message, object? currentState, CancellationToken ct)
        {
            // State is an int counter
            var count = currentState is int c ? c + 1 : 1;

            var output = new FunctionOutput
            {
                Key = message.PartitionKey,
                Value = System.Text.Encoding.UTF8.GetBytes($"{{\"count\":{count}}}"),
                Headers = new Dictionary<string, string> { ["x-aggregate-type"] = "count" }
            };

            return Task.FromResult<(object?, IReadOnlyList<FunctionOutput>)>(
                (count, new[] { output }));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    public static class StreamFunctionExample
    {
        public static async Task RunAsync(EventStreamingCoordinator coordinator)
        {
            Console.WriteLine("=== Stream Functions Example ===\n");

            // ── 1. Create a FunctionManager ───────────────────────────────────
            var stateStore = new InMemoryFunctionStateStore();
            using var loggerFactory = Microsoft.Extensions.Logging.LoggerFactory.Create(b => b.AddConsole());
            var windowManager = new WindowManager(loggerFactory.CreateLogger<WindowManager>());
            var storageProvider = coordinator.StorageProvider;

            await using var funcManager = new FunctionManager(storageProvider, stateStore, windowManager, loggerFactory);
            Console.WriteLine("FunctionManager created.\n");

            // ── 2. Deploy a filter function (expression-based) ────────────────
            Console.WriteLine("--- Deploy Filter Function ---");
            var filterConfig = new FunctionConfig
            {
                Name = "high-value-orders",
                InputTopic = "orders",
                OutputTopic = "orders.high-value",
                Type = FunctionType.Filter,
                Expression = "payload.Total > 100",
                ConsumerGroup = "fn-filter-high-value"
            };

            var filterResult = await funcManager.DeployAsync(filterConfig);
            Console.WriteLine($"  Filter deployed: {filterResult.Success} — {filterResult.Message}");

            // ── 3. Deploy a map function (expression-based) ───────────────────
            Console.WriteLine("\n--- Deploy Map Function ---");
            var mapConfig = new FunctionConfig
            {
                Name = "order-summary",
                InputTopic = "orders",
                OutputTopic = "orders.summaries",
                Type = FunctionType.Map,
                Expression = "{ OrderId: payload.OrderId, Total: payload.Total }",
                ConsumerGroup = "fn-map-summary"
            };

            var mapResult = await funcManager.DeployAsync(mapConfig);
            Console.WriteLine($"  Map deployed: {mapResult.Success} — {mapResult.Message}");

            // ── 4. Deploy an aggregate function with tumbling window ──────────
            Console.WriteLine("\n--- Deploy Windowed Aggregate Function ---");
            var aggConfig = new FunctionConfig
            {
                Name = "order-count-per-minute",
                InputTopic = "orders",
                OutputTopic = "orders.counts",
                Type = FunctionType.Aggregate,
                AggregateExpression = "COUNT()",
                KeyExpression = "payload.CustomerId",
                Window = new WindowConfig
                {
                    Type = WindowType.Tumbling,
                    Size = TimeSpan.FromMinutes(1),
                    GracePeriod = TimeSpan.FromSeconds(5)
                },
                ConsumerGroup = "fn-agg-counts"
            };

            var aggResult = await funcManager.DeployAsync(aggConfig);
            Console.WriteLine($"  Aggregate deployed: {aggResult.Success} — {aggResult.Message}");

            // ── 5. Start and list all functions ───────────────────────────────
            Console.WriteLine("\n--- Start All & List ---");
            await funcManager.StartAsync("high-value-orders");
            await funcManager.StartAsync("order-summary");
            await funcManager.StartAsync("order-count-per-minute");

            foreach (var info in funcManager.ListAll())
            {
                Console.WriteLine($"  Function: {info.Name}, Type={info.Type}, Status={info.Status}, " +
                                  $"In={info.InputTopic} → Out={info.OutputTopic}");
            }

            // ── 6. Pause, resume, stop lifecycle ──────────────────────────────
            Console.WriteLine("\n--- Lifecycle Operations ---");
            await funcManager.PauseAsync("order-summary");
            Console.WriteLine($"  order-summary paused: Status={funcManager.GetStatus("order-summary")?.Status}");

            await funcManager.ResumeAsync("order-summary");
            Console.WriteLine($"  order-summary resumed: Status={funcManager.GetStatus("order-summary")?.Status}");

            await funcManager.StopAsync("order-summary");
            Console.WriteLine($"  order-summary stopped: Status={funcManager.GetStatus("order-summary")?.Status}");

            // ── 7. Clean up ───────────────────────────────────────────────────
            await funcManager.DeleteAsync("high-value-orders");
            await funcManager.DeleteAsync("order-summary");
            await funcManager.DeleteAsync("order-count-per-minute");

            Console.WriteLine("\n=== Stream Functions Example Complete ===");
        }
    }
}
