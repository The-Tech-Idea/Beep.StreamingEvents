using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Demo.Shared;

namespace TheTechIdea.Beep.StreamandEvents.Demo.Examples.SingleNode;

internal sealed class SingleNodeQuickStartDemo : DemoNodeBase
{
    protected override string DefaultConfigFile => Path.Combine("config", "single-node.json");
    protected override string BannerTitle => "   Beep Streaming — Single-Node Quick Start ";
    protected override bool ShowIdleNotice => false;

    protected override async Task<int> ExecuteAsync(DemoNodeContext context, CancellationToken cancellationToken)
    {
        var nodeId = context.Options.NodeId;
        var topicDescriptors = DemoTopicCreator.CreateTopics(["quickstart"], fallbackOwnerService: "single-node-demo");

        Console.WriteLine($"[{nodeId}] Single-node quick start: create one topic, publish three messages, and consume them back.");

        await DemoTopicCreator.EnsureTopicsAsync(context.Coordinator, topicDescriptors, cancellationToken).ConfigureAwait(false);
        await DemoTopicCreator.WaitForTopicsAsync(
            context.Coordinator,
            context.Runtime.StorageProvider,
            topicDescriptors,
            TimeSpan.FromMilliseconds(250),
            cancellationToken).ConfigureAwait(false);

        using var consumerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var consumedAllMessages = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var consumedCount = 0;

        var consumerTask = RunConsumerAsync(
            context.Coordinator,
            nodeId,
            onMessage: () =>
            {
                if (Interlocked.Increment(ref consumedCount) >= 3)
                {
                    consumedAllMessages.TrySetResult(true);
                }
            },
            consumerCts.Token);

        await PublishMessagesAsync(context.Coordinator, nodeId, cancellationToken).ConfigureAwait(false);

        var completedTask = await Task.WhenAny(
            consumedAllMessages.Task,
            Task.Delay(TimeSpan.FromSeconds(10), cancellationToken)).ConfigureAwait(false);

        if (completedTask != consumedAllMessages.Task)
        {
            Console.Error.WriteLine($"[{nodeId}] Quick-start consumer did not receive all messages within the timeout window.");
            consumerCts.Cancel();

            try
            {
                await consumerTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }

            return 1;
        }

        consumerCts.Cancel();

        try
        {
            await consumerTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        Console.WriteLine($"[{nodeId}] Quick-start complete. Re-run with the same config to inspect persisted file-backed topic data.");
        return 0;
    }

    private static async Task PublishMessagesAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        CancellationToken cancellationToken)
    {
        for (var sequence = 1; sequence <= 3; sequence++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(300), cancellationToken).ConfigureAwait(false);

            var payload = new QuickStartPayload(
                Sequence: sequence,
                Message: $"hello-from-{nodeId}-{sequence}",
                SentAt: DateTime.UtcNow);

            var result = await coordinator.PublishAsync(new EventEnvelope<QuickStartPayload>
            {
                Topic = "quickstart",
                EventType = "quickstart.message",
                Source = nodeId,
                Payload = payload
            }, cancellationToken).ConfigureAwait(false);

            Console.WriteLine(
                $"[{nodeId}] QUICKSTART publish #{sequence} → {(result.Success ? "OK" : $"FAIL({result.FailureReason})")}");
        }
    }

    private static async Task RunConsumerAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        Action onMessage,
        CancellationToken cancellationToken)
    {
        var subscription = new SubscriptionDescriptor
        {
            TopicName = "quickstart",
            GroupPolicy = new ConsumerGroupPolicy { GroupId = $"quickstart-consumer-{nodeId}" }
        };

        try
        {
            await coordinator.ConsumeAsync<QuickStartPayload>(subscription, async (received, _) =>
            {
                var payload = received.Envelope.Payload;
                Console.WriteLine(
                    $"[{nodeId}] QUICKSTART consume #{payload.Sequence} ← {payload.Message} at {payload.SentAt:HH:mm:ss}");
                onMessage();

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

    private sealed record QuickStartPayload(int Sequence, string Message, DateTime SentAt);
}