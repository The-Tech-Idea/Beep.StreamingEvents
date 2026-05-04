using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Demo.Shared;
using TheTechIdea.Beep.StreamandEvents.Functions;

namespace TheTechIdea.Beep.StreamandEvents.Demo.Examples.Functions;

internal sealed class FunctionsDemo : DemoNodeBase
{
    private string? _isolatedConfigFile;

    protected override string DefaultConfigFile => _isolatedConfigFile ??= CreateIsolatedConfigFile();
    protected override string BannerTitle => "   Beep Streaming - Functions Demo          ";
    protected override bool ShowIdleNotice => false;

    protected override async Task<int> ExecuteAsync(DemoNodeContext context, CancellationToken cancellationToken)
    {
        var nodeId = context.Options.NodeId;
        var demoConfig = ResolveDemoConfig(context.Options.Configuration);
        var topicDescriptors = DemoTopicCreator.CreateTopics(
            [demoConfig.InputTopic, demoConfig.HighValueTopic, demoConfig.EnrichedTopic, demoConfig.CountsTopic],
            fallbackOwnerService: "functions-demo");

        Console.WriteLine($"[{nodeId}] Functions demo: deploy custom filter, map, and aggregate functions through FunctionManager, then validate their output topics.");

        await DemoTopicCreator.EnsureTopicsAsync(context.Coordinator, topicDescriptors, cancellationToken).ConfigureAwait(false);
        await DemoTopicCreator.WaitForTopicsAsync(
            context.Coordinator,
            context.Runtime.StorageProvider,
            topicDescriptors,
            TimeSpan.FromMilliseconds(250),
            cancellationToken).ConfigureAwait(false);

        using var loggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Warning));
        await using var windowManager = new WindowManager(loggerFactory.CreateLogger<WindowManager>());
        await using var functionManager = new FunctionManager(
            context.Runtime.StorageProvider,
            new InMemoryFunctionStateStore(),
            windowManager,
            loggerFactory);

        var filterConfig = new FunctionConfig
        {
            Name = "high-value-orders",
            InputTopic = demoConfig.InputTopic,
            OutputTopic = demoConfig.HighValueTopic,
            Type = FunctionType.Filter,
            ClassName = typeof(HighValueOrderFilterFunction).AssemblyQualifiedName,
            ConsumerGroup = "fn-demo-filter",
            Properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["threshold"] = demoConfig.HighValueThreshold.ToString(System.Globalization.CultureInfo.InvariantCulture)
            }
        };

        var mapConfig = new FunctionConfig
        {
            Name = "order-enrichment",
            InputTopic = demoConfig.InputTopic,
            OutputTopic = demoConfig.EnrichedTopic,
            Type = FunctionType.Map,
            ClassName = typeof(OrderEnrichmentFunction).AssemblyQualifiedName,
            ConsumerGroup = "fn-demo-map"
        };

        var aggregateConfig = new FunctionConfig
        {
            Name = "order-counter",
            InputTopic = demoConfig.InputTopic,
            OutputTopic = demoConfig.CountsTopic,
            Type = FunctionType.Aggregate,
            ClassName = typeof(OrderCounterFunction).AssemblyQualifiedName,
            ConsumerGroup = "fn-demo-aggregate"
        };

        foreach (var config in new[] { filterConfig, mapConfig, aggregateConfig })
        {
            var deployResult = await functionManager.DeployAsync(config, cancellationToken).ConfigureAwait(false);
            if (!deployResult.Success)
            {
                Console.Error.WriteLine($"[{nodeId}] Failed to deploy function '{config.Name}': {deployResult.Message}");
                return 1;
            }

            var started = await functionManager.StartAsync(config.Name, cancellationToken).ConfigureAwait(false);
            if (!started)
            {
                Console.Error.WriteLine($"[{nodeId}] Function '{config.Name}' deployed but could not be started.");
                return 1;
            }

            Console.WriteLine($"[{nodeId}] function started -> {config.Name} ({config.Type})");
        }

        foreach (var order in CreateOrders())
        {
            await context.Runtime.StorageProvider.AppendAsync(demoConfig.InputTopic, 0, order, cancellationToken).ConfigureAwait(false);
            Console.WriteLine($"[{nodeId}] input append -> {order.EventId} total={order.Headers["x-total"]}");
        }

        var outputsReady = await WaitForOutputsAsync(context.Runtime.StorageProvider, demoConfig, cancellationToken).ConfigureAwait(false);
        var highValueMessages = await context.Runtime.StorageProvider.ReadAsync(demoConfig.HighValueTopic, 0, 0, 10, cancellationToken).ConfigureAwait(false);
        var enrichedMessages = await context.Runtime.StorageProvider.ReadAsync(demoConfig.EnrichedTopic, 0, 0, 10, cancellationToken).ConfigureAwait(false);
        var countMessages = await context.Runtime.StorageProvider.ReadAsync(demoConfig.CountsTopic, 0, 0, 10, cancellationToken).ConfigureAwait(false);
        var statuses = functionManager.ListAll();

        Console.WriteLine($"[{nodeId}] high-value outputs -> {highValueMessages.Count}; enriched outputs -> {enrichedMessages.Count}; aggregate outputs -> {countMessages.Count}");
        foreach (var status in statuses)
        {
            Console.WriteLine($"[{nodeId}] function status -> {status.Name} status={status.Status} processed={status.MessagesProcessed} errors={status.ErrorCount}");
        }

        if (!outputsReady || highValueMessages.Count != 2 || enrichedMessages.Count != 3 || countMessages.Count != 3)
        {
            Console.Error.WriteLine($"[{nodeId}] Functions demo did not produce the expected output counts within the timeout window.");
            return 1;
        }

        var missingEnrichmentHeader = enrichedMessages.Any(message => !message.Headers.ContainsKey("x-enriched-at"));
        if (missingEnrichmentHeader)
        {
            Console.Error.WriteLine($"[{nodeId}] Enriched messages were produced but at least one is missing the x-enriched-at header.");
            return 1;
        }

        var aggregateStateByCustomer = countMessages
            .Select(message => (message.Key, Payload: JsonSerializer.Deserialize<OrderCountPayload>(message.Value)))
            .Where(tuple => tuple.Payload is not null)
            .GroupBy(tuple => tuple.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Last().Payload!.Count, StringComparer.OrdinalIgnoreCase);

        if (!aggregateStateByCustomer.TryGetValue("customer-1", out var customerOneCount) || customerOneCount != 2
            || !aggregateStateByCustomer.TryGetValue("customer-2", out var customerTwoCount) || customerTwoCount != 1)
        {
            Console.Error.WriteLine($"[{nodeId}] Aggregate output did not converge to the expected per-customer order counts.");
            return 1;
        }

        foreach (var message in highValueMessages)
        {
            Console.WriteLine($"[{nodeId}] high-value -> {message.EventId} total={message.Headers["x-total"]} customer={message.Key}");
        }

        foreach (var message in enrichedMessages)
        {
            Console.WriteLine($"[{nodeId}] enriched -> {Encoding.UTF8.GetString(message.Value)}");
        }

        Console.WriteLine($"[{nodeId}] final aggregate counts -> customer-1={customerOneCount}, customer-2={customerTwoCount}");
        Console.WriteLine($"[{nodeId}] Functions demo complete. The runtime deployed three custom functions through FunctionManager and processed the same input topic into filter, transform, and aggregate outputs.");
        return 0;
    }

    private static async Task<bool> WaitForOutputsAsync(
        IStreamStorageProvider storageProvider,
        FunctionsDemoConfig config,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));

        try
        {
            while (true)
            {
                timeoutCts.Token.ThrowIfCancellationRequested();

                var highValueMessages = await storageProvider.ReadAsync(config.HighValueTopic, 0, 0, 10, timeoutCts.Token).ConfigureAwait(false);
                var enrichedMessages = await storageProvider.ReadAsync(config.EnrichedTopic, 0, 0, 10, timeoutCts.Token).ConfigureAwait(false);
                var countMessages = await storageProvider.ReadAsync(config.CountsTopic, 0, 0, 10, timeoutCts.Token).ConfigureAwait(false);

                if (highValueMessages.Count >= 2 && enrichedMessages.Count >= 3 && countMessages.Count >= 3)
                    return true;

                await Task.Delay(TimeSpan.FromMilliseconds(100), timeoutCts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static IReadOnlyList<StoredMessage> CreateOrders()
    {
        return new[]
        {
            CreateOrderMessage("ORD-FUNC-001", "customer-1", 250m),
            CreateOrderMessage("ORD-FUNC-002", "customer-1", 85m),
            CreateOrderMessage("ORD-FUNC-003", "customer-2", 175m)
        };
    }

    private static StoredMessage CreateOrderMessage(string orderId, string customerId, decimal total)
    {
        var payload = new OrderCreatedPayload(orderId, customerId, total);
        return new StoredMessage
        {
            Key = customerId,
            Value = JsonSerializer.SerializeToUtf8Bytes(payload),
            Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["x-order-id"] = orderId,
                ["x-customer-id"] = customerId,
                ["x-total"] = total.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
            },
            EventType = "order-created",
            EventId = orderId,
            Timestamp = DateTime.UtcNow
        };
    }

    private static FunctionsDemoConfig ResolveDemoConfig(IConfiguration configuration)
    {
        return new FunctionsDemoConfig(
            InputTopic: configuration["demo:functions:inputTopic"] ?? "orders.functions.input",
            HighValueTopic: configuration["demo:functions:highValueTopic"] ?? "orders.functions.high-value",
            EnrichedTopic: configuration["demo:functions:enrichedTopic"] ?? "orders.functions.enriched",
            CountsTopic: configuration["demo:functions:countsTopic"] ?? "orders.functions.counts",
            HighValueThreshold: int.TryParse(configuration["demo:functions:highValueThreshold"], out var threshold) ? threshold : 100);
    }

    private static string CreateIsolatedConfigFile()
    {
        var templatePath = ResolveTemplateConfigPath();
        var root = JsonNode.Parse(File.ReadAllText(templatePath))?.AsObject()
            ?? throw new InvalidOperationException($"Unable to load demo config template '{templatePath}'.");

        var runId = $"{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
        var storageDir = Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "functions", runId);
        var nodeDataDir = Path.Combine(storageDir, "node");
        var tempConfigDir = Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "configs");
        Directory.CreateDirectory(tempConfigDir);

        var storage = root["storage"] as JsonObject ?? new JsonObject();
        root["storage"] = storage;

        var file = storage["file"] as JsonObject ?? new JsonObject();
        storage["file"] = file;
        file["dataDir"] = nodeDataDir;

        var configPath = Path.Combine(tempConfigDir, $"functions-{runId}.json");
        File.WriteAllText(configPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return configPath;
    }

    private static string ResolveTemplateConfigPath()
    {
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "config", "functions.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "Beep.StreamingEvents.Web", "Beep.StreamingEvents.Demo.Node", "config", "functions.json"),
            Path.Combine(AppContext.BaseDirectory, "config", "functions.json")
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        throw new FileNotFoundException(
            "Unable to locate the functions demo config template.",
            string.Join(Environment.NewLine, candidates));
    }

    private sealed record FunctionsDemoConfig(
        string InputTopic,
        string HighValueTopic,
        string EnrichedTopic,
        string CountsTopic,
        int HighValueThreshold);
}

internal sealed record OrderCreatedPayload(string OrderId, string CustomerId, decimal Total);
internal sealed record OrderEnrichedPayload(string OrderId, string CustomerId, decimal Total, string Priority, DateTimeOffset EnrichedAt);
internal sealed record OrderCountPayload(string CustomerId, int Count);

public sealed class HighValueOrderFilterFunction : IStatelessFunction
{
    private FunctionContext? _context;
    private decimal _threshold = 100m;

    public string Name => _context?.Config.Name ?? "high-value-orders";
    public FunctionType Type => FunctionType.Filter;
    public FunctionStatus Status { get; private set; } = FunctionStatus.Stopped;

    public Task InitializeAsync(FunctionContext context, CancellationToken ct = default)
    {
        _context = context;
        if (context.Config.Properties.TryGetValue("threshold", out var thresholdText)
            && decimal.TryParse(thresholdText, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var parsedThreshold))
        {
            _threshold = parsedThreshold;
        }

        Status = FunctionStatus.Deploying;
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        Status = FunctionStatus.Running;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        Status = FunctionStatus.Stopped;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<FunctionOutput>> ProcessAsync(StoredMessage input, CancellationToken ct = default)
    {
        if (!input.Headers.TryGetValue("x-total", out var totalText)
            || !decimal.TryParse(totalText, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var total)
            || total <= _threshold)
        {
            return Task.FromResult<IReadOnlyList<FunctionOutput>>(Array.Empty<FunctionOutput>());
        }

        return Task.FromResult<IReadOnlyList<FunctionOutput>>(new[]
        {
            new FunctionOutput
            {
                Topic = _context?.Config.OutputTopic,
                Key = input.Key,
                Value = input.Value,
                Headers = new Dictionary<string, string>(input.Headers, StringComparer.OrdinalIgnoreCase)
                {
                    ["x-filter"] = "high-value"
                },
                EventType = input.EventType
            }
        });
    }

    public ValueTask DisposeAsync()
    {
        Status = FunctionStatus.Stopped;
        return ValueTask.CompletedTask;
    }
}

public sealed class OrderEnrichmentFunction : IStatelessFunction
{
    private FunctionContext? _context;

    public string Name => _context?.Config.Name ?? "order-enrichment";
    public FunctionType Type => FunctionType.Map;
    public FunctionStatus Status { get; private set; } = FunctionStatus.Stopped;

    public Task InitializeAsync(FunctionContext context, CancellationToken ct = default)
    {
        _context = context;
        Status = FunctionStatus.Deploying;
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        Status = FunctionStatus.Running;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        Status = FunctionStatus.Stopped;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<FunctionOutput>> ProcessAsync(StoredMessage input, CancellationToken ct = default)
    {
        var order = JsonSerializer.Deserialize<OrderCreatedPayload>(input.Value)
            ?? throw new InvalidOperationException("Order payload could not be deserialized.");

        var enriched = new OrderEnrichedPayload(
            order.OrderId,
            order.CustomerId,
            order.Total,
            order.Total >= 200m ? "priority" : "standard",
            DateTimeOffset.UtcNow);

        return Task.FromResult<IReadOnlyList<FunctionOutput>>(new[]
        {
            new FunctionOutput
            {
                Topic = _context?.Config.OutputTopic,
                Key = input.Key,
                Value = JsonSerializer.SerializeToUtf8Bytes(enriched),
                Headers = new Dictionary<string, string>(input.Headers, StringComparer.OrdinalIgnoreCase)
                {
                    ["x-enriched-at"] = enriched.EnrichedAt.ToString("O")
                },
                EventType = "order-enriched"
            }
        });
    }

    public ValueTask DisposeAsync()
    {
        Status = FunctionStatus.Stopped;
        return ValueTask.CompletedTask;
    }
}

public sealed class OrderCounterFunction : IStatefulFunction
{
    public string Name => "order-counter";
    public FunctionType Type => FunctionType.Aggregate;
    public FunctionStatus Status { get; private set; } = FunctionStatus.Stopped;

    public Task InitializeAsync(FunctionContext context, CancellationToken ct = default)
    {
        Status = FunctionStatus.Deploying;
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        Status = FunctionStatus.Running;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        Status = FunctionStatus.Stopped;
        return Task.CompletedTask;
    }

    public Task<(object? NewState, IReadOnlyList<FunctionOutput> Outputs)> ProcessAsync(
        StoredMessage input,
        object? currentState,
        CancellationToken ct = default)
    {
        var count = currentState switch
        {
            int intValue => intValue + 1,
            long longValue => checked((int)longValue) + 1,
            JsonElement json when json.ValueKind == JsonValueKind.Number && json.TryGetInt32(out var value) => value + 1,
            _ => 1
        };

        var output = new FunctionOutput
        {
            Topic = null,
            Key = input.Key,
            Value = JsonSerializer.SerializeToUtf8Bytes(new OrderCountPayload(input.Key, count)),
            Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["x-aggregate-type"] = "count"
            },
            EventType = "order-count"
        };

        return Task.FromResult<(object?, IReadOnlyList<FunctionOutput>)>((count, new[] { output }));
    }

    public ValueTask DisposeAsync()
    {
        Status = FunctionStatus.Stopped;
        return ValueTask.CompletedTask;
    }
}