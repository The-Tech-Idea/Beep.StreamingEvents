// ============================================================================
// Example: Message Scheduling — Delayed Delivery, Cancel, List
// ============================================================================
// Demonstrates the IMessageScheduler API for scheduling messages to be
// delivered at a future time, with delay helpers, cancellation, and
// pending message listing.
//
// Key classes: MessageSchedulerService, IMessageScheduler,
//              ScheduledMessage, ScheduledMessageStatus
//
// Config file: scheduling.properties
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Scheduling;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public record ReminderEvent(string UserId, string Message, DateTime ScheduledFor);
    public record PromotionEvent(string CampaignId, string Discount, DateTime StartsAt);

    public static class SchedulingExample
    {
        public static async Task RunAsync(EventStreamingCoordinator coordinator)
        {
            Console.WriteLine("=== Message Scheduling Example ===\n");

            // ── 1. Create scheduler ───────────────────────────────────────────
            Console.WriteLine("--- Create Scheduler ---");
            await using var scheduler = new MessageSchedulerService(
                coordinator.Broker,
                coordinator.Serializer,
                tickInterval: TimeSpan.FromSeconds(1));

            await scheduler.StartAsync();
            Console.WriteLine("  Scheduler started (1s check interval)\n");

            // ── 2. Schedule a message for absolute delivery time ──────────────
            Console.WriteLine("--- Schedule Absolute ---");
            var deliverAt = DateTimeOffset.UtcNow.AddMinutes(30);
            var reminderEnvelope = new EventEnvelope<ReminderEvent>
            {
                EventType = "user.reminder",
                Topic = "notifications",
                PartitionKey = "user-42",
                Payload = new ReminderEvent("user-42", "Your trial expires tomorrow!", DateTime.UtcNow.AddDays(1))
            };

            var scheduleId1 = await scheduler.ScheduleAsync(
                "notifications",
                reminderEnvelope,
                deliverAt);
            Console.WriteLine($"  Scheduled reminder: ID={scheduleId1}");
            Console.WriteLine($"  Deliver at: {deliverAt:O}\n");

            // ── 3. Schedule with relative delay ───────────────────────────────
            Console.WriteLine("--- Schedule Delayed ---");
            var promoEnvelope = new EventEnvelope<PromotionEvent>
            {
                EventType = "marketing.promotion",
                Topic = "campaigns",
                PartitionKey = "campaign-summer",
                Payload = new PromotionEvent("campaign-summer", "20% OFF", DateTime.UtcNow.AddHours(6))
            };

            var scheduleId2 = await scheduler.DelayAsync(
                "campaigns",
                promoEnvelope,
                delay: TimeSpan.FromHours(6));
            Console.WriteLine($"  Scheduled promotion: ID={scheduleId2}");
            Console.WriteLine($"  Delay: 6 hours\n");

            // Schedule a few more for listing
            var scheduleId3 = await scheduler.DelayAsync(
                "notifications",
                reminderEnvelope,
                delay: TimeSpan.FromMinutes(15));

            var scheduleId4 = await scheduler.DelayAsync(
                "notifications",
                reminderEnvelope,
                delay: TimeSpan.FromHours(1));

            // ── 4. Get scheduled message details ─────────────────────────────
            Console.WriteLine("--- Get Scheduled Message ---");
            var msg = await scheduler.GetAsync(scheduleId1);
            if (msg != null)
            {
                Console.WriteLine($"  ScheduleId:   {msg.ScheduleId}");
                Console.WriteLine($"  Topic:        {msg.Topic}");
                Console.WriteLine($"  DeliverAt:    {msg.DeliverAt:O}");
                Console.WriteLine($"  Status:       {msg.Status}");
                Console.WriteLine($"  EventId:      {msg.EventId}");
                Console.WriteLine($"  PartitionKey: {msg.PartitionKey}\n");
            }

            // ── 5. List pending messages ──────────────────────────────────────
            Console.WriteLine("--- List Pending ---");
            var pending = await scheduler.ListPendingAsync("notifications");
            foreach (var p in pending)
            {
                Console.WriteLine($"  {p.ScheduleId}: topic={p.Topic}, " +
                                  $"deliverAt={p.DeliverAt:HH:mm:ss}, status={p.Status}");
            }
            Console.WriteLine($"  Total pending: {pending.Count}\n");

            // ── 6. Cancel a scheduled message ─────────────────────────────────
            Console.WriteLine("--- Cancel Message ---");
            var cancelled = await scheduler.CancelAsync(scheduleId3);
            Console.WriteLine($"  Cancel {scheduleId3}: {cancelled}");

            var cancelledMsg = await scheduler.GetAsync(scheduleId3);
            Console.WriteLine($"  Status after cancel: {cancelledMsg?.Status}\n");

            // ── 7. Final pending count ────────────────────────────────────────
            var remainingPending = await scheduler.ListPendingAsync("notifications");
            Console.WriteLine($"  Remaining pending: {remainingPending.Count}");

            // ── 8. Stop scheduler ─────────────────────────────────────────────
            await scheduler.StopAsync();
            Console.WriteLine("\n  Scheduler stopped.");

            Console.WriteLine("\n=== Message Scheduling Example Complete ===");
        }
    }
}
