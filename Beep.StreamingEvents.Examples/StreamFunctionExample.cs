// ============================================================================
// Example: Stream Functions — Custom Filter, Map, Aggregate
// ============================================================================
// Demonstrates deploying stateless and stateful stream functions using the
// current FunctionManager contract. The runtime now loads custom functions via
// FunctionConfig.ClassName, so this sample uses self-contained custom classes
// instead of relying on expression strings that are not executed yet.
//
// Key classes: FunctionManager, FunctionConfig, IStatelessFunction,
//              IStatefulFunction, FunctionContext, WindowManager
//
// Config file: stream-function.properties
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Functions;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    // ── Custom stateless filter ──────────────────────────────────────────────

    /// <summary>
    /// Routes only high-value order events to the output topic.
    /// </summary>
    public sealed class HighValueOrderFilterFunction : IStatelessFunction
    {
        private FunctionContext? _context;

        public string Name => _context?.Config.Name ?? "high-value-orders";
        public FunctionType Type => FunctionType.Filter;
        public FunctionStatus Status { get; private set; }

        public Task InitializeAsync(FunctionContext context, CancellationToken ct)
        {
            _context = context;
            Status = FunctionStatus.Deploying;
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken ct)
        {
            Status = FunctionStatus.Running;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken ct)
        {
            Status = FunctionStatus.Stopped;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<FunctionOutput>> ProcessAsync(StoredMessage message, CancellationToken ct)
        {
            if (!message.Headers.TryGetValue("x-total", out var totalText)
                || !decimal.TryParse(totalText, out var total)
                || total <= 100m)
            {
                return Task.FromResult<IReadOnlyList<FunctionOutput>>(Array.Empty<FunctionOutput>());
            }

            var output = new FunctionOutput
            {
                Topic = _context?.Config.OutputTopic,
                Key = message.Key,
                Value = message.Value,
                Headers = new Dictionary<string, string>(message.Headers)
                {
                    ["x-filter"] = "high-value"
                },
                EventType = message.EventType
            };

            return Task.FromResult<IReadOnlyList<FunctionOutput>>(new[] { output });
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    // ── Custom stateless function ─────────────────────────────────────────────

    /// <summary>
    /// A stateless function that enriches order events with a processing timestamp.
    /// </summary>
    public sealed class OrderEnrichmentFunction : IStatelessFunction
    {
        public string Name => _context?.Config.Name ?? "order-enrichment";
        public FunctionType Type => FunctionType.Map;
        public FunctionStatus Status { get; private set; }

        private FunctionContext? _context;

        public Task InitializeAsync(FunctionContext context, CancellationToken ct)
        {
            _context = context;
            Status = FunctionStatus.Deploying;
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken ct)
        {
            Status = FunctionStatus.Running;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken ct)
        {
            Status = FunctionStatus.Stopped;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<FunctionOutput>> ProcessAsync(StoredMessage message, CancellationToken ct)
        {
            // Enrich with processing timestamp header
            var output = new FunctionOutput
            {
                Topic = _context?.Config.OutputTopic,
                Key = message.Key,
                Value = message.Value,
                Headers = new Dictionary<string, string>(message.Headers)
                {
                    ["x-enriched-at"] = DateTimeOffset.UtcNow.ToString("O")
                },
                EventType = message.EventType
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
            Status = FunctionStatus.Deploying;
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken ct)
        {
            Status = FunctionStatus.Running;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken ct)
        {
            Status = FunctionStatus.Stopped;
            return Task.CompletedTask;
        }

        public Task<(object? NewState, IReadOnlyList<FunctionOutput> Outputs)> ProcessAsync(
            StoredMessage message, object? currentState, CancellationToken ct)
        {
            // State is an int counter
            var count = currentState switch
            {
                int intValue => intValue + 1,
                long longValue => checked((int)longValue) + 1,
                JsonElement element when element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var jsonValue) => jsonValue + 1,
                _ => 1
            };

            var output = new FunctionOutput
            {
                Topic = "orders.counts",
                Key = message.Key,
                Value = Encoding.UTF8.GetBytes($"{{\"count\":{count}}}"),
                Headers = new Dictionary<string, string> { ["x-aggregate-type"] = "count" },
                EventType = "order-count"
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
            _ = coordinator;

            // ── 1. Create a FunctionManager ───────────────────────────────────
            var stateStore = new InMemoryFunctionStateStore();
            using var loggerFactory = Microsoft.Extensions.Logging.LoggerFactory.Create(b => b.AddConsole());
            var windowManager = new WindowManager(loggerFactory.CreateLogger<WindowManager>());
            await using var storageProvider = new InMemoryStorageProvider();
            await storageProvider.InitializeAsync();
            await EnsureTopicAsync(storageProvider, "orders");
            await EnsureTopicAsync(storageProvider, "orders.high-value");
            await EnsureTopicAsync(storageProvider, "orders.enriched");
            await EnsureTopicAsync(storageProvider, "orders.counts");

            await using var funcManager = new FunctionManager(storageProvider, stateStore, windowManager, loggerFactory);
            Console.WriteLine("FunctionManager created.\n");

            // ── 2. Deploy custom functions through the ClassName path ─────────
            Console.WriteLine("--- Deploy Filter Function ---");
            var filterConfig = new FunctionConfig
            {
                Name = "high-value-orders",
                InputTopic = "orders",
                OutputTopic = "orders.high-value",
                Type = FunctionType.Filter,
                ClassName = typeof(HighValueOrderFilterFunction).AssemblyQualifiedName,
                ConsumerGroup = "fn-filter-high-value"
            };

            var filterResult = await funcManager.DeployAsync(filterConfig);
            Console.WriteLine($"  Filter deployed: {filterResult.Success} — {filterResult.Message}");

            // ── 3. Deploy a custom map function ───────────────────────────────
            Console.WriteLine("\n--- Deploy Map Function ---");
            var mapConfig = new FunctionConfig
            {
                Name = "order-enrichment",
                InputTopic = "orders",
                OutputTopic = "orders.enriched",
                Type = FunctionType.Map,
                ClassName = typeof(OrderEnrichmentFunction).AssemblyQualifiedName,
                ConsumerGroup = "fn-map-enrichment"
            };

            var mapResult = await funcManager.DeployAsync(mapConfig);
            Console.WriteLine($"  Map deployed: {mapResult.Success} — {mapResult.Message}");

            // ── 4. Deploy a custom stateful aggregate function ────────────────
            Console.WriteLine("\n--- Deploy Aggregate Function ---");
            var aggConfig = new FunctionConfig
            {
                Name = "order-counter",
                InputTopic = "orders",
                OutputTopic = "orders.counts",
                Type = FunctionType.Aggregate,
                ClassName = typeof(OrderCounterFunction).AssemblyQualifiedName,
                ConsumerGroup = "fn-agg-counts"
            };

            var aggResult = await funcManager.DeployAsync(aggConfig);
            Console.WriteLine($"  Aggregate deployed: {aggResult.Success} — {aggResult.Message}");

            await SeedOrdersAsync(storageProvider);

            // ── 5. Start and list all functions ───────────────────────────────
            Console.WriteLine("\n--- Start All & List ---");
            await funcManager.StartAsync("high-value-orders");
            await funcManager.StartAsync("order-enrichment");
            await funcManager.StartAsync("order-counter");

            await Task.Delay(250);

            foreach (var info in funcManager.ListAll())
            {
                Console.WriteLine($"  Function: {info.Name}, Type={info.Type}, Status={info.Status}, " +
                                  $"In={info.InputTopic} → Out={info.OutputTopic}");
            }

            var highValueMessages = await storageProvider.ReadAsync("orders.high-value", 0, 0, 10);
            var enrichedMessages = await storageProvider.ReadAsync("orders.enriched", 0, 0, 10);
            var countMessages = await storageProvider.ReadAsync("orders.counts", 0, 0, 10);

            Console.WriteLine($"  High-value outputs: {highValueMessages.Count}");
            Console.WriteLine($"  Enriched outputs: {enrichedMessages.Count}");
            Console.WriteLine("  Aggregate outputs: " + string.Join(", ",
                countMessages.Select(m => Encoding.UTF8.GetString(m.Value))));

            // ── 6. Pause, resume, stop lifecycle ──────────────────────────────
            Console.WriteLine("\n--- Lifecycle Operations ---");
            await funcManager.PauseAsync("order-enrichment");
            Console.WriteLine($"  order-enrichment paused: Status={funcManager.GetStatus("order-enrichment")?.Status}");

            await funcManager.ResumeAsync("order-enrichment");
            Console.WriteLine($"  order-enrichment resumed: Status={funcManager.GetStatus("order-enrichment")?.Status}");

            await funcManager.StopAsync("order-enrichment");
            Console.WriteLine($"  order-enrichment stopped: Status={funcManager.GetStatus("order-enrichment")?.Status}");

            // ── 7. Clean up ───────────────────────────────────────────────────
            await funcManager.DeleteAsync("high-value-orders");
            await funcManager.DeleteAsync("order-enrichment");
            await funcManager.DeleteAsync("order-counter");

            Console.WriteLine("\n=== Stream Functions Example Complete ===");
        }

        private static async Task EnsureTopicAsync(InMemoryStorageProvider storageProvider, string topicName)
        {
            if (!await storageProvider.TopicExistsAsync(topicName))
                await storageProvider.CreateTopicAsync(topicName, 1, TopicStorageConfig.Default);
        }

        private static async Task SeedOrdersAsync(InMemoryStorageProvider storageProvider)
        {
            var messages = new[]
            {
                CreateOrderMessage("customer-1", 250m, "ORD-1001"),
                CreateOrderMessage("customer-1", 85m, "ORD-1002"),
                CreateOrderMessage("customer-2", 175m, "ORD-1003")
            };

            foreach (var message in messages)
                await storageProvider.AppendAsync("orders", 0, message);
        }

        private static StoredMessage CreateOrderMessage(string customerId, decimal total, string orderId)
        {
            return new StoredMessage
            {
                Key = customerId,
                Value = Encoding.UTF8.GetBytes($"{{\"orderId\":\"{orderId}\",\"customerId\":\"{customerId}\",\"total\":{total}}}"),
                Headers = new Dictionary<string, string>
                {
                    ["x-order-id"] = orderId,
                    ["x-customer-id"] = customerId,
                    ["x-total"] = total.ToString("0.##")
                },
                EventType = "order-created",
                EventId = orderId,
                Timestamp = DateTime.UtcNow
            };
        }
    }
}
