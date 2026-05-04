using System.Text.Json;
using System.Text.Json.Nodes;
using System.Collections.Concurrent;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Demo.Shared;

namespace TheTechIdea.Beep.StreamandEvents.Demo.Examples.DlqRetry;

internal sealed class DlqRetryDemo : DemoNodeBase
{
    private string? _isolatedConfigFile;

    protected override string DefaultConfigFile => _isolatedConfigFile ??= CreateIsolatedConfigFile();
    protected override string BannerTitle => "   Beep Streaming - DLQ Retry Demo          ";
    protected override bool ShowIdleNotice => false;

    protected override async Task<int> ExecuteAsync(DemoNodeContext context, CancellationToken cancellationToken)
    {
        var nodeId = context.Options.NodeId;
        var dlqReprocessor = context.Runtime.Services.DlqReprocessor;
        var deadLetterWriter = context.Runtime.Services.DeadLetterWriter;
        if (dlqReprocessor is null || deadLetterWriter is null)
        {
            Console.Error.WriteLine($"[{nodeId}] DLQ services are not configured for this runtime.");
            return 1;
        }

        const string topicName = "orders-dlq-demo";
        var dlqTopicName = $"{topicName}.dlq";
        var topicDescriptors = DemoTopicCreator.CreateTopics([topicName], fallbackOwnerService: "dlq-retry-demo");

        await DemoTopicCreator.EnsureTopicsAsync(context.Coordinator, topicDescriptors, cancellationToken).ConfigureAwait(false);
        await DemoTopicCreator.WaitForTopicsAsync(
            context.Coordinator,
            context.Runtime.StorageProvider,
            topicDescriptors,
            TimeSpan.FromMilliseconds(250),
            cancellationToken).ConfigureAwait(false);

        Console.WriteLine($"[{nodeId}] DLQ retry demo: publish valid and poison messages, dead-letter the poison event, then replay it after remediation.");

        var processedOrderIds = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        var poisonAttempts = 0;
        var poisonRemediated = false;
        var validMessagesProcessed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var replayComplete = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        using var consumerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var consumerTask = RunConsumerAsync(
            context.Coordinator,
            topicName,
            nodeId,
            processedOrderIds,
            validMessagesProcessed,
            replayComplete,
            () => poisonRemediated,
            () => Interlocked.Increment(ref poisonAttempts),
            consumerCts.Token);

        await PublishMessagesAsync(context.Coordinator, topicName, nodeId, cancellationToken).ConfigureAwait(false);

        var initialReady = await WaitForInitialFlowAsync(dlqReprocessor, dlqTopicName, validMessagesProcessed.Task, cancellationToken).ConfigureAwait(false);
        if (!initialReady)
        {
            Console.Error.WriteLine($"[{nodeId}] Timed out waiting for the poison message to reach the DLQ.");
            consumerCts.Cancel();
            await AwaitConsumerShutdownAsync(consumerTask).ConfigureAwait(false);
            return 1;
        }

        Console.WriteLine($"[{nodeId}] Poison message exhausted {poisonAttempts} attempts and reached {dlqTopicName}.");

        var dryRun = await dlqReprocessor.ReprocessAsync(new DlqReprocessRequest
        {
            DlqTopicName = dlqTopicName,
            MaxMessages = 10,
            Mode = DlqReprocessMode.DryRun
        }, cancellationToken).ConfigureAwait(false);
        foreach (var line in dryRun.DryRunMessages ?? Array.Empty<string>())
            Console.WriteLine($"[{nodeId}] {line}");

        await foreach (var envelope in dlqReprocessor.PeekAsync(dlqTopicName, 10, cancellationToken).ConfigureAwait(false))
        {
            Console.WriteLine(
                $"[{nodeId}] DLQ peek -> {envelope.OriginalEventId} from {envelope.OriginalTopic}; reason={envelope.FailureReason}; retries={envelope.RetryCount}");
            break;
        }

        poisonRemediated = true;
        var replayResult = await dlqReprocessor.ReprocessAsync(new DlqReprocessRequest
        {
            DlqTopicName = dlqTopicName,
            MaxMessages = 10,
            ResetRetryCount = true,
            Mode = DlqReprocessMode.RetryOriginalTopic
        }, cancellationToken).ConfigureAwait(false);

        Console.WriteLine(
            $"[{nodeId}] Reprocess result -> replayed={replayResult.Reprocessed}, skipped={replayResult.Skipped}, failed={replayResult.Failed}");

        var replayedSuccessfully = await WaitForReplayAsync(dlqReprocessor, dlqTopicName, replayComplete.Task, cancellationToken).ConfigureAwait(false);
        if (!replayedSuccessfully)
        {
            Console.Error.WriteLine($"[{nodeId}] Timed out waiting for the replayed poison message to succeed.");
            consumerCts.Cancel();
            await AwaitConsumerShutdownAsync(consumerTask).ConfigureAwait(false);
            return 1;
        }

        var deadLetterRecords = await deadLetterWriter.QueryAsync(topicName, 10, cancellationToken).ConfigureAwait(false);
        var replayedRecord = deadLetterRecords.FirstOrDefault(record => string.Equals(record.OriginalEventId, "evt-poison-1", StringComparison.Ordinal));
        var remainingDepth = await dlqReprocessor.GetDlqDepthAsync(dlqTopicName, cancellationToken).ConfigureAwait(false);
        Console.WriteLine($"[{nodeId}] DLQ status after replay -> {replayedRecord?.Status ?? "missing"}; remaining depth={remainingDepth}");

        consumerCts.Cancel();
        await AwaitConsumerShutdownAsync(consumerTask).ConfigureAwait(false);

        Console.WriteLine($"[{nodeId}] DLQ retry demo complete. File-backed replay now republishes from the DLQ using the stored payload and headers.");
        return 0;
    }

    private static async Task<bool> WaitForInitialFlowAsync(
        IDlqReprocessor dlqReprocessor,
        string dlqTopicName,
        Task validMessagesTask,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));

        try
        {
            while (true)
            {
                timeoutCts.Token.ThrowIfCancellationRequested();

                if (validMessagesTask.IsCompletedSuccessfully
                    && await dlqReprocessor.GetDlqDepthAsync(dlqTopicName, cancellationToken).ConfigureAwait(false) > 0)
                    return true;

                await Task.Delay(TimeSpan.FromMilliseconds(250), timeoutCts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static async Task<bool> WaitForReplayAsync(
        IDlqReprocessor dlqReprocessor,
        string dlqTopicName,
        Task replayTask,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));

        try
        {
            while (true)
            {
                timeoutCts.Token.ThrowIfCancellationRequested();

                if (replayTask.IsCompletedSuccessfully
                    && await dlqReprocessor.GetDlqDepthAsync(dlqTopicName, cancellationToken).ConfigureAwait(false) == 0)
                    return true;

                await Task.Delay(TimeSpan.FromMilliseconds(250), timeoutCts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static async Task PublishMessagesAsync(
        EventStreamingCoordinator coordinator,
        string topicName,
        string nodeId,
        CancellationToken cancellationToken)
    {
        var messages = new[]
        {
            new RetryOrderPayload("evt-ok-1", "ORD-OK-1", ShouldFail: false, TotalAmount: 25m),
            new RetryOrderPayload("evt-poison-1", "ORD-POISON-1", ShouldFail: true, TotalAmount: 99m),
            new RetryOrderPayload("evt-ok-2", "ORD-OK-2", ShouldFail: false, TotalAmount: 42m)
        };

        foreach (var payload in messages)
        {
            var result = await coordinator.PublishAsync(new EventEnvelope<RetryOrderPayload>
            {
                EventId = payload.EventId,
                Topic = topicName,
                EventType = "orders.demo.RetryOrder",
                Source = nodeId,
                Payload = payload
            }, cancellationToken).ConfigureAwait(false);

            Console.WriteLine($"[{nodeId}] publish {payload.OrderId} -> {(result.Success ? "OK" : $"FAIL({result.FailureReason})")}");
        }
    }

    private static async Task RunConsumerAsync(
        EventStreamingCoordinator coordinator,
        string topicName,
        string nodeId,
        ConcurrentDictionary<string, byte> processedOrderIds,
        TaskCompletionSource<bool> validMessagesProcessed,
        TaskCompletionSource<bool> replayComplete,
        Func<bool> poisonRemediated,
        Func<int> incrementPoisonAttempts,
        CancellationToken cancellationToken)
    {
        var subscription = new SubscriptionDescriptor
        {
            TopicName = topicName,
            GroupPolicy = new ConsumerGroupPolicy { GroupId = $"dlq-demo-{nodeId}" }
        };

        var retryPolicy = new StreamRetryPolicy
        {
            MaxAttempts = 3,
            BaseDelay = TimeSpan.FromMilliseconds(150),
            BackoffMode = BackoffMode.Fixed,
            MaxDelay = TimeSpan.FromMilliseconds(150),
            SendToDeadLetterOnExhaustion = true
        };

        try
        {
            await coordinator.ConsumeAsync<RetryOrderPayload>(subscription, async (received, _) =>
            {
                var payload = received.Envelope.Payload;
                if (payload.ShouldFail && !poisonRemediated())
                {
                    var attempt = incrementPoisonAttempts();
                    Console.WriteLine($"[{nodeId}] consume {payload.OrderId} attempt {attempt} -> FAIL (simulated poison message)");
                    throw new InvalidOperationException("Simulated poison message");
                }

                processedOrderIds.TryAdd(payload.OrderId, 0);
                Console.WriteLine($"[{nodeId}] consume {payload.OrderId} -> OK");

                if (processedOrderIds.ContainsKey("ORD-OK-1") && processedOrderIds.ContainsKey("ORD-OK-2"))
                    validMessagesProcessed.TrySetResult(true);

                if (payload.OrderId == "ORD-POISON-1")
                    replayComplete.TrySetResult(true);

                return EventProcessingResult.Success(
                    received.Envelope.EventId,
                    received.Envelope.Topic,
                    TimeSpan.Zero);
            }, retryPolicy, cancellationToken).ConfigureAwait(false);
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

    private static string CreateIsolatedConfigFile()
    {
        var templatePath = ResolveTemplateConfigPath();
        var root = JsonNode.Parse(File.ReadAllText(templatePath))?.AsObject()
            ?? throw new InvalidOperationException($"Unable to load demo config template '{templatePath}'.");

        var runId = $"{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
        var storageDir = Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "dlq-retry", runId);
        var tempConfigDir = Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "configs");
        Directory.CreateDirectory(tempConfigDir);

        var storage = root["storage"] as JsonObject ?? new JsonObject();
        root["storage"] = storage;

        var file = storage["file"] as JsonObject ?? new JsonObject();
        storage["file"] = file;
        file["dataDir"] = storageDir;

        var configPath = Path.Combine(tempConfigDir, $"dlq-retry-{runId}.json");
        File.WriteAllText(configPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return configPath;
    }

    private static string ResolveTemplateConfigPath()
    {
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "config", "dlq-retry.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "Beep.StreamingEvents.Web", "Beep.StreamingEvents.Demo.Node", "config", "dlq-retry.json"),
            Path.Combine(AppContext.BaseDirectory, "config", "dlq-retry.json")
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        throw new FileNotFoundException(
            "Unable to locate the DLQ retry demo config template.",
            string.Join(Environment.NewLine, candidates));
    }

    private sealed record RetryOrderPayload(string EventId, string OrderId, bool ShouldFail, decimal TotalAmount);
}