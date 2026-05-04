using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Demo.Shared;

namespace TheTechIdea.Beep.StreamandEvents.Demo.Examples.SagaPattern;

internal sealed class SagaPatternDemo : DemoNodeBase
{
    private const string OrderCommandTopic = "orders-saga.fulfillment.requested";
    private const string OrderAcceptedTopic = "orders-saga.fulfillment.accepted";
    private const string PaymentCommandTopic = "payments-saga.charge.requested";
    private const string PaymentCompletedTopic = "payments-saga.charge.completed";
    private const string InventoryCommandTopic = "inventory-saga.reserve.requested";
    private const string InventoryCompletedTopic = "inventory-saga.reserve.completed";
    private const string ShippingCommandTopic = "shipping-saga.dispatch.requested";
    private const string ShippingCompletedTopic = "shipping-saga.dispatch.completed";

    private string? _isolatedConfigFile;

    protected override string DefaultConfigFile => _isolatedConfigFile ??= CreateIsolatedConfigFile();
    protected override string BannerTitle => "   Beep Streaming - Saga Pattern Demo       ";
    protected override bool ShowIdleNotice => false;

    protected override async Task<int> ExecuteAsync(DemoNodeContext context, CancellationToken cancellationToken)
    {
        var nodeId = context.Options.NodeId;
        var stateStore = new FileSagaStateStore<OrderFulfillmentState>(ResolveStorageDataDir(context.Options));
        var sessions = new ConcurrentDictionary<string, SagaSession>(StringComparer.Ordinal);
        var orchestrator = context.Coordinator.CreateSaga(BuildSteps(nodeId), stateStore);

        var topicDescriptors = DemoTopicCreator.CreateTopics(
        [
            OrderCommandTopic,
            OrderAcceptedTopic,
            PaymentCommandTopic,
            PaymentCompletedTopic,
            InventoryCommandTopic,
            InventoryCompletedTopic,
            ShippingCommandTopic,
            ShippingCompletedTopic
        ], fallbackOwnerService: "saga-pattern-demo");

        await DemoTopicCreator.EnsureTopicsAsync(context.Coordinator, topicDescriptors, cancellationToken).ConfigureAwait(false);
        await DemoTopicCreator.WaitForTopicsAsync(
            context.Coordinator,
            context.Runtime.StorageProvider,
            topicDescriptors,
            TimeSpan.FromMilliseconds(250),
            cancellationToken).ConfigureAwait(false);

        Console.WriteLine($"[{nodeId}] Saga demo: run one successful order and one shipping failure to show forward progress and reverse-order compensation.");

        using var workerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var workerTasks = new[]
        {
            RunOrderServiceAsync(context.Coordinator, nodeId, workerCts.Token),
            RunPaymentServiceAsync(context.Coordinator, nodeId, workerCts.Token),
            RunInventoryServiceAsync(context.Coordinator, nodeId, workerCts.Token),
            RunShippingServiceAsync(context.Coordinator, nodeId, workerCts.Token),
            RunReplyRouterAsync<OrderAcceptedEvent>(context.Coordinator, nodeId, OrderAcceptedTopic, orchestrator, stateStore, sessions, workerCts.Token),
            RunReplyRouterAsync<PaymentChargedEvent>(context.Coordinator, nodeId, PaymentCompletedTopic, orchestrator, stateStore, sessions, workerCts.Token),
            RunReplyRouterAsync<InventoryReservedEvent>(context.Coordinator, nodeId, InventoryCompletedTopic, orchestrator, stateStore, sessions, workerCts.Token),
            RunReplyRouterAsync<ShipmentDispatchResult>(context.Coordinator, nodeId, ShippingCompletedTopic, orchestrator, stateStore, sessions, workerCts.Token)
        };

        try
        {
            var successfulSession = SagaSession.Create(
                orderId: "ORD-SAGA-OK-1",
                customerId: "CUST-OK-1",
                amount: 149.95m,
                quantity: 2,
                shippingAddress: "100 Success Ave",
                shouldFailShipping: false);
            sessions[successfulSession.CorrelationId] = successfulSession;

            await StartSagaAsync(orchestrator, successfulSession, nodeId, cancellationToken).ConfigureAwait(false);
            var successfulInstance = await WaitForSagaOutcomeAsync(stateStore, successfulSession, cancellationToken).ConfigureAwait(false);
            if (successfulInstance is null || successfulInstance.Status != SagaStatus.Completed)
            {
                Console.Error.WriteLine($"[{nodeId}] Timed out waiting for the successful saga to reach Completed.");
                return 1;
            }

            WriteSagaSummary(nodeId, successfulSession, successfulInstance);

            var failingSession = SagaSession.Create(
                orderId: "ORD-SAGA-FAIL-1",
                customerId: "CUST-FAIL-1",
                amount: 219.50m,
                quantity: 1,
                shippingAddress: "500 Compensation Rd",
                shouldFailShipping: true);
            sessions[failingSession.CorrelationId] = failingSession;

            await StartSagaAsync(orchestrator, failingSession, nodeId, cancellationToken).ConfigureAwait(false);
            var compensatedInstance = await WaitForSagaOutcomeAsync(stateStore, failingSession, cancellationToken).ConfigureAwait(false);
            if (compensatedInstance is null || compensatedInstance.Status != SagaStatus.Compensated)
            {
                Console.Error.WriteLine($"[{nodeId}] Timed out waiting for the failing saga to compensate.");
                return 1;
            }

            WriteSagaSummary(nodeId, failingSession, compensatedInstance);
            Console.WriteLine($"[{nodeId}] Saga pattern demo complete. Shipping failure triggered reverse-order compensation across inventory, payment, and order acceptance.");
            return 0;
        }
        finally
        {
            workerCts.Cancel();
            await AwaitWorkersAsync(workerTasks).ConfigureAwait(false);
        }
    }

    private static List<SagaStep<OrderFulfillmentState, object>> BuildSteps(string nodeId)
    {
        return
        [
            new SagaStep<OrderFulfillmentState, object>
            {
                StepName = "AcceptOrder",
                ExpectedReplyTopic = OrderAcceptedTopic,
                ExpectedReplyType = typeof(OrderAcceptedEvent).FullName!,
                TimeoutAfter = TimeSpan.FromSeconds(15),
                Handle = (state, evt, _) =>
                {
                    var accepted = (OrderAcceptedEvent)evt;
                    state.OrderId = accepted.OrderId;
                    state.CustomerId = accepted.CustomerId;
                    state.Amount = accepted.Amount;
                    state.Quantity = accepted.Quantity;
                    state.ShippingAddress = accepted.ShippingAddress;
                    state.OrderAccepted = true;
                    Console.WriteLine($"[{nodeId}] saga {accepted.OrderId} -> order accepted");
                    return Task.FromResult(state);
                },
                Compensate = (state, _) =>
                {
                    state.OrderCancelled = true;
                    state.CompensationActions.Add("CancelOrder");
                    Console.WriteLine($"[{nodeId}] compensate {state.OrderId} -> cancel order");
                    return Task.CompletedTask;
                }
            },
            new SagaStep<OrderFulfillmentState, object>
            {
                StepName = "ChargePayment",
                ExpectedReplyTopic = PaymentCompletedTopic,
                ExpectedReplyType = typeof(PaymentChargedEvent).FullName!,
                TimeoutAfter = TimeSpan.FromSeconds(15),
                Handle = (state, evt, _) =>
                {
                    var charged = (PaymentChargedEvent)evt;
                    state.PaymentCharged = true;
                    state.PaymentTransactionId = charged.TransactionId;
                    Console.WriteLine($"[{nodeId}] saga {charged.OrderId} -> payment charged ({charged.TransactionId})");
                    return Task.FromResult(state);
                },
                Compensate = (state, _) =>
                {
                    state.PaymentRefunded = true;
                    state.CompensationActions.Add("RefundPayment");
                    Console.WriteLine($"[{nodeId}] compensate {state.OrderId} -> refund payment");
                    return Task.CompletedTask;
                }
            },
            new SagaStep<OrderFulfillmentState, object>
            {
                StepName = "ReserveInventory",
                ExpectedReplyTopic = InventoryCompletedTopic,
                ExpectedReplyType = typeof(InventoryReservedEvent).FullName!,
                TimeoutAfter = TimeSpan.FromSeconds(15),
                Handle = (state, evt, _) =>
                {
                    var reserved = (InventoryReservedEvent)evt;
                    state.InventoryReserved = true;
                    state.InventoryReservationId = reserved.ReservationId;
                    Console.WriteLine($"[{nodeId}] saga {reserved.OrderId} -> inventory reserved ({reserved.ReservationId})");
                    return Task.FromResult(state);
                },
                Compensate = (state, _) =>
                {
                    state.InventoryReleased = true;
                    state.CompensationActions.Add("ReleaseInventory");
                    Console.WriteLine($"[{nodeId}] compensate {state.OrderId} -> release inventory");
                    return Task.CompletedTask;
                }
            },
            new SagaStep<OrderFulfillmentState, object>
            {
                StepName = "DispatchShipment",
                ExpectedReplyTopic = ShippingCompletedTopic,
                ExpectedReplyType = typeof(ShipmentDispatchResult).FullName!,
                TimeoutAfter = TimeSpan.FromSeconds(15),
                Handle = (state, evt, _) =>
                {
                    var shipped = (ShipmentDispatchResult)evt;
                    if (!shipped.Success)
                        throw new InvalidOperationException(shipped.FailureReason ?? "Shipping dispatch failed.");

                    state.ShipmentDispatched = true;
                    state.TrackingNumber = shipped.TrackingNumber ?? string.Empty;
                    Console.WriteLine($"[{nodeId}] saga {shipped.OrderId} -> shipment dispatched ({shipped.TrackingNumber})");
                    return Task.FromResult(state);
                }
            }
        ];
    }

    private static async Task StartSagaAsync(
        SagaOrchestrator<OrderFulfillmentState> orchestrator,
        SagaSession session,
        string nodeId,
        CancellationToken cancellationToken)
    {
        Console.WriteLine($"[{nodeId}] start saga {session.SagaId} for {session.OrderId} (shipping failure={session.ShouldFailShipping})");

        await orchestrator.StartAsync(
            sagaId: session.SagaId,
            correlationId: session.CorrelationId,
            commandTopic: OrderCommandTopic,
            initialCommand: new SubmitOrderCommand(
                session.OrderId,
                session.CustomerId,
                session.Amount,
                session.Quantity,
                session.ShippingAddress),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static async Task<SagaInstance<OrderFulfillmentState>?> WaitForSagaOutcomeAsync(
        FileSagaStateStore<OrderFulfillmentState> stateStore,
        SagaSession session,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(20));

        try
        {
            await session.Completion.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        return await stateStore.LoadAsync(session.SagaId, cancellationToken).ConfigureAwait(false);
    }

    private static void WriteSagaSummary(string nodeId, SagaSession session, SagaInstance<OrderFulfillmentState> instance)
    {
        var state = instance.State;
        var compensationTrail = state.CompensationActions.Count == 0
            ? "none"
            : string.Join(" -> ", state.CompensationActions);

        Console.WriteLine(
            $"[{nodeId}] saga summary {session.OrderId}: status={instance.Status}, payment={state.PaymentCharged}, inventory={state.InventoryReserved}, shipped={state.ShipmentDispatched}, compensations={compensationTrail}");
    }

    private static async Task RunOrderServiceAsync(EventStreamingCoordinator coordinator, string nodeId, CancellationToken cancellationToken)
    {
        var subscription = CreateSubscription(OrderCommandTopic, $"{nodeId}-orders-service");
        await coordinator.ConsumeAsync<SubmitOrderCommand>(subscription, async (received, ct) =>
        {
            var command = received.Envelope.Payload;
            Console.WriteLine($"[{nodeId}] order service -> accept {command.OrderId}");

            await PublishOrThrowAsync(
                coordinator,
                OrderAcceptedTopic,
                nodeId,
                received.Envelope.CorrelationId,
                received.Envelope.EventId,
                new OrderAcceptedEvent(command.OrderId, command.CustomerId, command.Amount, command.Quantity, command.ShippingAddress),
                ct).ConfigureAwait(false);

            return EventProcessingResult.Success(received.Envelope.EventId, received.Envelope.Topic, TimeSpan.Zero);
        }, new StreamRetryPolicy { MaxAttempts = 1 }, cancellationToken).ConfigureAwait(false);
    }

    private static async Task RunPaymentServiceAsync(EventStreamingCoordinator coordinator, string nodeId, CancellationToken cancellationToken)
    {
        var subscription = CreateSubscription(PaymentCommandTopic, $"{nodeId}-payments-service");
        await coordinator.ConsumeAsync<ChargePaymentCommand>(subscription, async (received, ct) =>
        {
            var command = received.Envelope.Payload;
            var transactionId = $"txn-{command.OrderId.ToLowerInvariant()}-{Guid.NewGuid():N}";
            Console.WriteLine($"[{nodeId}] payment service -> charge {command.OrderId}");

            await PublishOrThrowAsync(
                coordinator,
                PaymentCompletedTopic,
                nodeId,
                received.Envelope.CorrelationId,
                received.Envelope.EventId,
                new PaymentChargedEvent(command.OrderId, transactionId),
                ct).ConfigureAwait(false);

            return EventProcessingResult.Success(received.Envelope.EventId, received.Envelope.Topic, TimeSpan.Zero);
        }, new StreamRetryPolicy { MaxAttempts = 1 }, cancellationToken).ConfigureAwait(false);
    }

    private static async Task RunInventoryServiceAsync(EventStreamingCoordinator coordinator, string nodeId, CancellationToken cancellationToken)
    {
        var subscription = CreateSubscription(InventoryCommandTopic, $"{nodeId}-inventory-service");
        await coordinator.ConsumeAsync<ReserveInventoryCommand>(subscription, async (received, ct) =>
        {
            var command = received.Envelope.Payload;
            var reservationId = $"inv-{command.OrderId.ToLowerInvariant()}-{Guid.NewGuid():N}";
            Console.WriteLine($"[{nodeId}] inventory service -> reserve {command.OrderId}");

            await PublishOrThrowAsync(
                coordinator,
                InventoryCompletedTopic,
                nodeId,
                received.Envelope.CorrelationId,
                received.Envelope.EventId,
                new InventoryReservedEvent(command.OrderId, reservationId),
                ct).ConfigureAwait(false);

            return EventProcessingResult.Success(received.Envelope.EventId, received.Envelope.Topic, TimeSpan.Zero);
        }, new StreamRetryPolicy { MaxAttempts = 1 }, cancellationToken).ConfigureAwait(false);
    }

    private static async Task RunShippingServiceAsync(EventStreamingCoordinator coordinator, string nodeId, CancellationToken cancellationToken)
    {
        var subscription = CreateSubscription(ShippingCommandTopic, $"{nodeId}-shipping-service");
        await coordinator.ConsumeAsync<DispatchShipmentCommand>(subscription, async (received, ct) =>
        {
            var command = received.Envelope.Payload;
            var result = command.ShouldFail
                ? new ShipmentDispatchResult(command.OrderId, false, null, "Shipping provider rejected the parcel.")
                : new ShipmentDispatchResult(command.OrderId, true, $"trk-{Guid.NewGuid():N}", null);

            Console.WriteLine($"[{nodeId}] shipping service -> {(result.Success ? "dispatch" : "reject")} {command.OrderId}");

            await PublishOrThrowAsync(
                coordinator,
                ShippingCompletedTopic,
                nodeId,
                received.Envelope.CorrelationId,
                received.Envelope.EventId,
                result,
                ct).ConfigureAwait(false);

            return EventProcessingResult.Success(received.Envelope.EventId, received.Envelope.Topic, TimeSpan.Zero);
        }, new StreamRetryPolicy { MaxAttempts = 1 }, cancellationToken).ConfigureAwait(false);
    }

    private static async Task RunReplyRouterAsync<TEvent>(
        EventStreamingCoordinator coordinator,
        string nodeId,
        string topicName,
        SagaOrchestrator<OrderFulfillmentState> orchestrator,
        FileSagaStateStore<OrderFulfillmentState> stateStore,
        ConcurrentDictionary<string, SagaSession> sessions,
        CancellationToken cancellationToken)
    {
        var subscription = CreateSubscription(topicName, $"{nodeId}-{SanitizeTopic(topicName)}-router");
        await coordinator.ConsumeAsync<TEvent>(subscription, async (received, ct) =>
        {
            var correlationId = received.Envelope.CorrelationId;
            if (string.IsNullOrWhiteSpace(correlationId) || !sessions.TryGetValue(correlationId, out var session))
            {
                Console.WriteLine($"[{nodeId}] reply router ignored {typeof(TEvent).Name} without a tracked correlation id.");
                return EventProcessingResult.Success(received.Envelope.EventId, received.Envelope.Topic, TimeSpan.Zero);
            }

            Console.WriteLine($"[{nodeId}] reply router -> {typeof(TEvent).Name} for {session.OrderId}");
            await orchestrator.HandleEventAsync(correlationId, received, ct).ConfigureAwait(false);

            var instance = await stateStore.LoadAsync(session.SagaId, ct).ConfigureAwait(false);
            if (instance is null)
                return EventProcessingResult.Success(received.Envelope.EventId, received.Envelope.Topic, TimeSpan.Zero);

            if (instance.Status == SagaStatus.WaitingForReply)
                await PublishNextCommandIfNeededAsync(coordinator, nodeId, session, instance, ct).ConfigureAwait(false);

            if (IsTerminal(instance.Status))
                session.Completion.TrySetResult(instance.Status);

            return EventProcessingResult.Success(received.Envelope.EventId, received.Envelope.Topic, TimeSpan.Zero);
        }, new StreamRetryPolicy { MaxAttempts = 1 }, cancellationToken).ConfigureAwait(false);
    }

    private static async Task PublishNextCommandIfNeededAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        SagaSession session,
        SagaInstance<OrderFulfillmentState> instance,
        CancellationToken cancellationToken)
    {
        if (!session.TryClaimNextCommand(instance.CurrentStepIndex))
            return;

        switch (instance.CurrentStepIndex)
        {
            case 1:
                Console.WriteLine($"[{nodeId}] orchestrator -> charge payment for {session.OrderId}");
                await PublishOrThrowAsync(
                    coordinator,
                    PaymentCommandTopic,
                    nodeId,
                    session.CorrelationId,
                    session.SagaId,
                    new ChargePaymentCommand(session.OrderId, session.CustomerId, session.Amount),
                    cancellationToken).ConfigureAwait(false);
                break;
            case 2:
                Console.WriteLine($"[{nodeId}] orchestrator -> reserve inventory for {session.OrderId}");
                await PublishOrThrowAsync(
                    coordinator,
                    InventoryCommandTopic,
                    nodeId,
                    session.CorrelationId,
                    session.SagaId,
                    new ReserveInventoryCommand(session.OrderId, session.Quantity),
                    cancellationToken).ConfigureAwait(false);
                break;
            case 3:
                Console.WriteLine($"[{nodeId}] orchestrator -> dispatch shipment for {session.OrderId}");
                await PublishOrThrowAsync(
                    coordinator,
                    ShippingCommandTopic,
                    nodeId,
                    session.CorrelationId,
                    session.SagaId,
                    new DispatchShipmentCommand(session.OrderId, session.ShippingAddress, session.ShouldFailShipping),
                    cancellationToken).ConfigureAwait(false);
                break;
        }
    }

    private static async Task PublishOrThrowAsync<TPayload>(
        EventStreamingCoordinator coordinator,
        string topic,
        string nodeId,
        string? correlationId,
        string? causationId,
        TPayload payload,
        CancellationToken cancellationToken)
    {
        var result = await coordinator.PublishAsync(new EventEnvelope<TPayload>
        {
            EventType = typeof(TPayload).FullName ?? typeof(TPayload).Name,
            Topic = topic,
            Source = nodeId,
            CorrelationId = correlationId,
            CausationId = causationId,
            Payload = payload
        }, cancellationToken).ConfigureAwait(false);

        if (!result.Success)
            throw new InvalidOperationException($"Failed to publish {typeof(TPayload).Name} to {topic}: {result.FailureReason}");
    }

    private static SubscriptionDescriptor CreateSubscription(string topicName, string groupId)
    {
        return new SubscriptionDescriptor
        {
            TopicName = topicName,
            GroupPolicy = new ConsumerGroupPolicy { GroupId = groupId }
        };
    }

    private static async Task AwaitWorkersAsync(IEnumerable<Task> workerTasks)
    {
        foreach (var workerTask in workerTasks)
        {
            try
            {
                await workerTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private static bool IsTerminal(SagaStatus status)
        => status is SagaStatus.Completed or SagaStatus.Compensated or SagaStatus.Failed or SagaStatus.TimedOut;

    private static string ResolveStorageDataDir(DemoNodeOptions options)
        => string.Equals(options.StorageDataDir, "(default)", StringComparison.Ordinal)
            ? Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "saga-pattern-default")
            : options.StorageDataDir;

    private static string SanitizeTopic(string topicName)
        => topicName.Replace('.', '-');

    private static string CreateIsolatedConfigFile()
    {
        var templatePath = ResolveTemplateConfigPath();
        var root = JsonNode.Parse(File.ReadAllText(templatePath))?.AsObject()
            ?? throw new InvalidOperationException($"Unable to load demo config template '{templatePath}'.");

        var runId = $"{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
        var storageDir = Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "saga-pattern", runId);
        var tempConfigDir = Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "configs");
        Directory.CreateDirectory(tempConfigDir);

        var storage = root["storage"] as JsonObject ?? new JsonObject();
        root["storage"] = storage;

        var file = storage["file"] as JsonObject ?? new JsonObject();
        storage["file"] = file;
        file["dataDir"] = storageDir;

        var configPath = Path.Combine(tempConfigDir, $"saga-pattern-{runId}.json");
        File.WriteAllText(configPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return configPath;
    }

    private static string ResolveTemplateConfigPath()
    {
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "config", "saga-pattern.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "Beep.StreamingEvents.Web", "Beep.StreamingEvents.Demo.Node", "config", "saga-pattern.json"),
            Path.Combine(AppContext.BaseDirectory, "config", "saga-pattern.json")
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        throw new FileNotFoundException(
            "Unable to locate the saga-pattern demo config template.",
            string.Join(Environment.NewLine, candidates));
    }

    private sealed class SagaSession
    {
        private int _nextCommandStepIndex = 1;

        private SagaSession(
            string sagaId,
            string correlationId,
            string orderId,
            string customerId,
            decimal amount,
            int quantity,
            string shippingAddress,
            bool shouldFailShipping)
        {
            SagaId = sagaId;
            CorrelationId = correlationId;
            OrderId = orderId;
            CustomerId = customerId;
            Amount = amount;
            Quantity = quantity;
            ShippingAddress = shippingAddress;
            ShouldFailShipping = shouldFailShipping;
            Completion = new TaskCompletionSource<SagaStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public string SagaId { get; }
        public string CorrelationId { get; }
        public string OrderId { get; }
        public string CustomerId { get; }
        public decimal Amount { get; }
        public int Quantity { get; }
        public string ShippingAddress { get; }
        public bool ShouldFailShipping { get; }
        public TaskCompletionSource<SagaStatus> Completion { get; }

        public static SagaSession Create(
            string orderId,
            string customerId,
            decimal amount,
            int quantity,
            string shippingAddress,
            bool shouldFailShipping)
        {
            return new SagaSession(
                sagaId: $"order-saga-{orderId.ToLowerInvariant()}-{Guid.NewGuid():N}",
                correlationId: $"corr-{Guid.NewGuid():N}",
                orderId: orderId,
                customerId: customerId,
                amount: amount,
                quantity: quantity,
                shippingAddress: shippingAddress,
                shouldFailShipping: shouldFailShipping);
        }

        public bool TryClaimNextCommand(int stepIndex)
            => Interlocked.CompareExchange(ref _nextCommandStepIndex, stepIndex + 1, stepIndex) == stepIndex;
    }

    private sealed class OrderFulfillmentState : ISagaState
    {
        public string OrderId { get; set; } = string.Empty;
        public string CustomerId { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public int Quantity { get; set; }
        public string ShippingAddress { get; set; } = string.Empty;
        public bool OrderAccepted { get; set; }
        public bool PaymentCharged { get; set; }
        public bool InventoryReserved { get; set; }
        public bool ShipmentDispatched { get; set; }
        public bool PaymentRefunded { get; set; }
        public bool InventoryReleased { get; set; }
        public bool OrderCancelled { get; set; }
        public string PaymentTransactionId { get; set; } = string.Empty;
        public string InventoryReservationId { get; set; } = string.Empty;
        public string TrackingNumber { get; set; } = string.Empty;
        public List<string> CompensationActions { get; set; } = [];
    }

    private sealed record SubmitOrderCommand(string OrderId, string CustomerId, decimal Amount, int Quantity, string ShippingAddress);
    private sealed record OrderAcceptedEvent(string OrderId, string CustomerId, decimal Amount, int Quantity, string ShippingAddress);
    private sealed record ChargePaymentCommand(string OrderId, string CustomerId, decimal Amount);
    private sealed record PaymentChargedEvent(string OrderId, string TransactionId);
    private sealed record ReserveInventoryCommand(string OrderId, int Quantity);
    private sealed record InventoryReservedEvent(string OrderId, string ReservationId);
    private sealed record DispatchShipmentCommand(string OrderId, string ShippingAddress, bool ShouldFail);
    private sealed record ShipmentDispatchResult(string OrderId, bool Success, string? TrackingNumber, string? FailureReason);
}