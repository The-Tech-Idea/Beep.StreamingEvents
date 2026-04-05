// ============================================================================
// Example: Saga Orchestration — Order Fulfillment
// ============================================================================
// Demonstrates a multi-step saga: Reserve → Charge → Ship with compensation
// on failure and configurable timeouts per step.
//
// Key classes: SagaOrchestrator<TState>, SagaStep<TState,TEvent>,
//              ISagaStateStore<TState>, InMemorySagaStateStore<TState>
// ============================================================================

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    // ── Domain DTOs ───────────────────────────────────────────────────────────

    /// <summary>Saga state that accumulates results from each step.</summary>
    public sealed class OrderFulfillmentState : ISagaState
    {
        public string OrderId { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public bool InventoryReserved { get; set; }
        public bool PaymentCharged { get; set; }
        public bool ShipmentDispatched { get; set; }
        public string TrackingNumber { get; set; } = string.Empty;
    }

    // Reply events from downstream services
    public record InventoryReservedEvent(string OrderId, int ItemsReserved);
    public record PaymentChargedEvent(string OrderId, string TransactionId);
    public record ShipmentDispatchedEvent(string OrderId, string TrackingNumber);

    // Commands published to downstream services
    public record ReserveInventoryCommand(string OrderId, int Quantity);
    public record ChargePaymentCommand(string OrderId, decimal Amount, string TransactionId);
    public record DispatchShipmentCommand(string OrderId, string Address);

    public static class SagaExample
    {
        public static async Task RunAsync(EventStreamingCoordinator coordinator)
        {
            // ── 1. Define saga steps ──────────────────────────────────────────

            var steps = new List<SagaStep<OrderFulfillmentState, object>>
            {
                // Step 0: Reserve inventory
                new SagaStep<OrderFulfillmentState, object>
                {
                    StepName = "ReserveInventory",
                    ExpectedReplyTopic = "inventory.order.reserved.v1",
                    ExpectedReplyType = typeof(InventoryReservedEvent).FullName!,
                    TimeoutAfter = TimeSpan.FromSeconds(30),
                    Handle = async (state, evt, ct) =>
                    {
                        var reserved = (InventoryReservedEvent)evt;
                        state.InventoryReserved = true;
                        Console.WriteLine($"  [Saga] Inventory reserved: {reserved.ItemsReserved} items");
                        return state;
                    },
                    Compensate = async (state, ct) =>
                    {
                        Console.WriteLine($"  [Saga] COMPENSATE: Releasing inventory for order {state.OrderId}");
                        await Task.Delay(50, ct); // simulate API call
                    }
                },

                // Step 1: Charge payment
                new SagaStep<OrderFulfillmentState, object>
                {
                    StepName = "ChargePayment",
                    ExpectedReplyTopic = "payments.order.charged.v1",
                    ExpectedReplyType = typeof(PaymentChargedEvent).FullName!,
                    TimeoutAfter = TimeSpan.FromSeconds(15),
                    Handle = async (state, evt, ct) =>
                    {
                        var charged = (PaymentChargedEvent)evt;
                        state.PaymentCharged = true;
                        Console.WriteLine($"  [Saga] Payment charged: txn={charged.TransactionId}");
                        return state;
                    },
                    Compensate = async (state, ct) =>
                    {
                        Console.WriteLine($"  [Saga] COMPENSATE: Refunding payment for order {state.OrderId}");
                        await Task.Delay(50, ct);
                    }
                },

                // Step 2: Dispatch shipment (final — no compensation needed)
                new SagaStep<OrderFulfillmentState, object>
                {
                    StepName = "DispatchShipment",
                    ExpectedReplyTopic = "shipping.order.dispatched.v1",
                    ExpectedReplyType = typeof(ShipmentDispatchedEvent).FullName!,
                    TimeoutAfter = TimeSpan.FromMinutes(2),
                    Handle = async (state, evt, ct) =>
                    {
                        var dispatched = (ShipmentDispatchedEvent)evt;
                        state.ShipmentDispatched = true;
                        state.TrackingNumber = dispatched.TrackingNumber;
                        Console.WriteLine($"  [Saga] Shipment dispatched: tracking={dispatched.TrackingNumber}");
                        return state;
                    }
                    // No compensate — shipment is the last step
                }
            };

            // ── 2. Create the saga orchestrator from the coordinator ──────────

            var stateStore = new InMemorySagaStateStore<OrderFulfillmentState>();
            SagaOrchestrator<OrderFulfillmentState> orchestrator =
                coordinator.CreateSaga(steps, stateStore);

            // ── 3. Start the saga ─────────────────────────────────────────────

            var sagaId = $"order-saga-{Guid.NewGuid():N}";
            var correlationId = $"corr-{Guid.NewGuid():N}";

            Console.WriteLine($"Starting order fulfillment saga: {sagaId}");

            var instance = await orchestrator.StartAsync(
                sagaId: sagaId,
                correlationId: correlationId,
                commandTopic: "inventory.order.reserve.v1",
                initialCommand: new ReserveInventoryCommand("ORD-1234", Quantity: 3));

            Console.WriteLine($"  Saga status: {instance.Status}");

            // ── 4. Simulate receiving reply events from downstream services ───

            // In production, replies arrive via topic subscriptions.
            // Here we call HandleEventAsync directly for demonstration.

            Console.WriteLine("\nSimulating InventoryReserved reply...");
            await orchestrator.HandleEventAsync(
                correlationId,
                WrapEvent(new InventoryReservedEvent("ORD-1234", ItemsReserved: 3)));

            Console.WriteLine("\nSimulating PaymentCharged reply...");
            await orchestrator.HandleEventAsync(
                correlationId,
                WrapEvent(new PaymentChargedEvent("ORD-1234", TransactionId: "txn-abc-123")));

            Console.WriteLine("\nSimulating ShipmentDispatched reply...");
            await orchestrator.HandleEventAsync(
                correlationId,
                WrapEvent(new ShipmentDispatchedEvent("ORD-1234", TrackingNumber: "TRACK-XYZ-789")));

            // ── 5. Verify final state ─────────────────────────────────────────

            var final = await stateStore.LoadAsync(sagaId);
            Console.WriteLine($"\nSaga completed!");
            Console.WriteLine($"  Status: {final?.Status}");
            Console.WriteLine($"  InventoryReserved: {final?.State?.InventoryReserved}");
            Console.WriteLine($"  PaymentCharged: {final?.State?.PaymentCharged}");
            Console.WriteLine($"  ShipmentDispatched: {final?.State?.ShipmentDispatched}");
            Console.WriteLine($"  TrackingNumber: {final?.State?.TrackingNumber}");
        }

        private static ReceivedEvent<T> WrapEvent<T>(T payload) => new()
        {
            Envelope = new EventEnvelope<T> { Payload = payload, EventType = typeof(T).Name },
            AckContext = new NoOpAckContext()
        };

        private sealed class NoOpAckContext : IAckContext
        {
            public Task AckAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
            public Task NackAsync(bool requeue = true, CancellationToken cancellationToken = default) => Task.CompletedTask;
        }
    }
}
