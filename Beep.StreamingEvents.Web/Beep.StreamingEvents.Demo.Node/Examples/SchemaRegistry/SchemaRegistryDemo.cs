using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Demo.Shared;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Demo.Examples.SchemaRegistry;

internal sealed class SchemaRegistryDemo : DemoNodeBase
{
    protected override string DefaultConfigFile => Path.Combine("config", "schema-registry.json");
    protected override string BannerTitle => "   Beep Streaming - Schema Registry Demo    ";
    protected override bool ShowIdleNotice => false;

    protected override async Task<int> ExecuteAsync(DemoNodeContext context, CancellationToken cancellationToken)
    {
        var nodeId = context.Options.NodeId;
        var registry = context.Runtime.Services.SchemaRegistryStore;
        if (registry is null)
        {
            Console.Error.WriteLine($"[{nodeId}] No ISchemaRegistry is configured for this runtime.");
            return 1;
        }

        var topicDescriptors = DemoTopicCreator.CreateTopics(["orders-schema"], fallbackOwnerService: "schema-registry-demo");

        Console.WriteLine($"[{nodeId}] Schema registry demo: register JSON schemas, test compatibility, validate payloads, and publish a schema-tagged event.");

        await DemoTopicCreator.EnsureTopicsAsync(context.Coordinator, topicDescriptors, cancellationToken).ConfigureAwait(false);
        await DemoTopicCreator.WaitForTopicsAsync(
            context.Coordinator,
            context.Runtime.StorageProvider,
            topicDescriptors,
            TimeSpan.FromMilliseconds(250),
            cancellationToken).ConfigureAwait(false);

        const string subject = "orders-schema-value";
        const string version1Schema = """
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "type": "object",
                            "required": ["OrderId", "CustomerId"],
              "properties": {
                                "OrderId": { "type": "string" },
                                "CustomerId": { "type": "string" }
              }
            }
            """;
        const string version2Schema = """
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "type": "object",
                            "required": ["OrderId", "CustomerId"],
              "properties": {
                                "OrderId": { "type": "string" },
                                "CustomerId": { "type": "string" },
                                "TotalAmount": { "type": "number" },
                                "OrderSource": { "type": "string", "enum": ["web", "mobile", "partner"] }
              }
            }
            """;
        const string breakingSchema = """
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "type": "object",
                            "required": ["OrderId", "TotalAmount"],
              "properties": {
                                "OrderId": { "type": "string" },
                                "TotalAmount": { "type": "number" },
                                "OrderSource": { "type": "string" }
              }
            }
            """;

        if (!ValidateSchemaSyntax(nodeId, "v1", version1Schema)
            || !ValidateSchemaSyntax(nodeId, "v2", version2Schema)
            || !ValidateSchemaSyntax(nodeId, "breaking", breakingSchema))
        {
            return 1;
        }

        await registry.SetCompatibilityModeAsync(subject, SchemaRegistryCompatibilityMode.Backward, cancellationToken).ConfigureAwait(false);

        var version1Entry = await registry.RegisterSchemaAsync(subject, version1Schema, StreamSchemaFormat.Json, cancellationToken).ConfigureAwait(false);
        Console.WriteLine($"[{nodeId}] Registered {subject} v{version1Entry.Version} (schemaId={version1Entry.SchemaId}).");

        var compatibleCandidate = await registry
            .CheckCompatibilityAsync(subject, version2Schema, SchemaRegistryCompatibilityMode.Backward, cancellationToken)
            .ConfigureAwait(false);
        if (!compatibleCandidate.IsCompatible)
        {
            Console.Error.WriteLine($"[{nodeId}] Expected version 2 to be backward-compatible, but it was rejected.");
            WriteLines(nodeId, compatibleCandidate.Violations, isError: true);
            return 1;
        }

        var version2Entry = await registry.RegisterSchemaAsync(subject, version2Schema, StreamSchemaFormat.Json, cancellationToken).ConfigureAwait(false);
        var storedVersions = await registry.ListVersionsAsync(subject, cancellationToken).ConfigureAwait(false);
        Console.WriteLine(
            $"[{nodeId}] Registered {subject} v{version2Entry.Version} (schemaId={version2Entry.SchemaId}); stored versions: {string.Join(", ", storedVersions)}.");

        var breakingCandidate = await registry
            .CheckCompatibilityAsync(subject, breakingSchema, SchemaRegistryCompatibilityMode.Backward, cancellationToken)
            .ConfigureAwait(false);
        if (breakingCandidate.IsCompatible)
        {
            Console.Error.WriteLine($"[{nodeId}] Breaking schema candidate was unexpectedly accepted.");
            return 1;
        }

        Console.WriteLine($"[{nodeId}] Rejected breaking schema candidate as expected:");
        WriteLines(nodeId, breakingCandidate.Violations, isError: false);

        var validPayload = new SchemaOrderPlacedPayload(
            OrderId: "ORD-1001",
            CustomerId: "customer-7",
            TotalAmount: 129.95m,
            OrderSource: "web");
        var validPayloadJson = SerializePayload(context.Runtime.Serializer, validPayload);
        var validPayloadValidation = SchemaValidator.Validate(version2Entry.SchemaDefinition, validPayloadJson, StreamSchemaFormat.Json);
        if (!validPayloadValidation.IsValid)
        {
            Console.Error.WriteLine($"[{nodeId}] Valid payload failed JSON Schema validation.");
            WriteLines(nodeId, validPayloadValidation.Errors, isError: true);
            return 1;
        }

        Console.WriteLine($"[{nodeId}] Valid payload passed JSON Schema validation.");

        const string invalidPayloadJson = """
            {
                            "OrderId": "ORD-1002",
                            "TotalAmount": 42.00,
                            "OrderSource": "ivr"
            }
            """;
        var invalidPayloadValidation = SchemaValidator.Validate(version2Entry.SchemaDefinition, invalidPayloadJson, StreamSchemaFormat.Json);
        if (invalidPayloadValidation.IsValid)
        {
            Console.Error.WriteLine($"[{nodeId}] Invalid payload was unexpectedly accepted.");
            return 1;
        }

        Console.WriteLine($"[{nodeId}] Invalid payload was rejected as expected:");
        WriteLines(nodeId, invalidPayloadValidation.Errors, isError: false);

        var resolvedSchema = await registry.GetSchemaByIdAsync(version2Entry.SchemaId, cancellationToken).ConfigureAwait(false);
        if (resolvedSchema is null)
        {
            Console.Error.WriteLine($"[{nodeId}] Could not resolve schema ID {version2Entry.SchemaId} from the registry.");
            return 1;
        }

        Console.WriteLine($"[{nodeId}] Resolved schema ID {resolvedSchema.SchemaId} back to {resolvedSchema.Subject} v{resolvedSchema.Version}.");

        using var consumerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var consumedAndValidated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var consumerTask = RunConsumerAsync(
            context.Coordinator,
            context.Runtime.Serializer,
            resolvedSchema,
            nodeId,
            consumedAndValidated,
            consumerCts.Token);

        var publishResult = await context.Coordinator.PublishAsync(new EventEnvelope<SchemaOrderPlacedPayload>
        {
            Topic = "orders-schema",
            EventType = "orders.schema.OrderPlaced",
            Source = nodeId,
            SchemaId = resolvedSchema.SchemaId.ToString(),
            Payload = validPayload
        }, cancellationToken).ConfigureAwait(false);

        if (!publishResult.Success)
        {
            Console.Error.WriteLine($"[{nodeId}] Publish failed: {publishResult.FailureReason}");
            consumerCts.Cancel();
            await AwaitConsumerShutdownAsync(consumerTask).ConfigureAwait(false);
            return 1;
        }

        Console.WriteLine($"[{nodeId}] Published schema-tagged event with schemaId={resolvedSchema.SchemaId}.");

        var completedTask = await Task.WhenAny(
            consumedAndValidated.Task,
            Task.Delay(TimeSpan.FromSeconds(10), cancellationToken)).ConfigureAwait(false);

        if (completedTask != consumedAndValidated.Task || !consumedAndValidated.Task.Result)
        {
            Console.Error.WriteLine($"[{nodeId}] Consumer did not validate the schema-tagged event within the timeout window.");
            consumerCts.Cancel();
            await AwaitConsumerShutdownAsync(consumerTask).ConfigureAwait(false);
            return 1;
        }

        consumerCts.Cancel();
        await AwaitConsumerShutdownAsync(consumerTask).ConfigureAwait(false);

        Console.WriteLine($"[{nodeId}] Schema registry demo complete. Payload validation is JSON Schema only today; Avro and Protobuf remain unsupported in this validation path.");
        return 0;
    }

    private static async Task RunConsumerAsync(
        EventStreamingCoordinator coordinator,
        IEventSerializer serializer,
        SchemaEntry schemaEntry,
        string nodeId,
        TaskCompletionSource<bool> consumedAndValidated,
        CancellationToken cancellationToken)
    {
        var subscription = new SubscriptionDescriptor
        {
            TopicName = "orders-schema",
            GroupPolicy = new ConsumerGroupPolicy { GroupId = $"schema-consumer-{nodeId}" }
        };

        try
        {
            await coordinator.ConsumeAsync<SchemaOrderPlacedPayload>(subscription, async (received, _) =>
            {
                var payload = received.Envelope.Payload;
                var payloadJson = SerializePayload(serializer, payload);
                var validation = SchemaValidator.Validate(schemaEntry.SchemaDefinition, payloadJson, schemaEntry.Format);
                if (!validation.IsValid)
                {
                    Console.Error.WriteLine($"[{nodeId}] CONSUME validation failed for {payload.OrderId}.");
                    WriteLines(nodeId, validation.Errors, isError: true);
                    consumedAndValidated.TrySetResult(false);

                    return EventProcessingResult.Failed(
                        received.Envelope.EventId,
                        received.Envelope.Topic,
                        "Payload failed schema validation.",
                        1);
                }

                Console.WriteLine(
                    $"[{nodeId}] CONSUME validated {payload.OrderId} for {payload.CustomerId} against schema v{schemaEntry.Version}.");
                consumedAndValidated.TrySetResult(true);

                return EventProcessingResult.Success(
                    received.Envelope.EventId,
                    received.Envelope.Topic,
                    TimeSpan.Zero);
            }, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task AwaitConsumerShutdownAsync(Task consumerTask)
    {
        try
        {
            await consumerTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static bool ValidateSchemaSyntax(string nodeId, string label, string schemaDefinition)
    {
        var syntaxError = SchemaValidator.ValidateSchemaSyntax(schemaDefinition, StreamSchemaFormat.Json);
        if (syntaxError is null)
        {
            return true;
        }

        Console.Error.WriteLine($"[{nodeId}] {label} schema has invalid JSON syntax: {syntaxError}");
        return false;
    }

    private static string SerializePayload<TPayload>(IEventSerializer serializer, TPayload payload)
        => System.Text.Encoding.UTF8.GetString(serializer.Serialize(payload).ToArray());

    private static void WriteLines(string nodeId, IReadOnlyList<string> lines, bool isError)
    {
        var writer = isError ? Console.Error : Console.Out;
        foreach (var line in lines)
        {
            writer.WriteLine($"[{nodeId}]   - {line}");
        }
    }

    private sealed record SchemaOrderPlacedPayload(
        string OrderId,
        string CustomerId,
        decimal TotalAmount,
        string OrderSource);
}