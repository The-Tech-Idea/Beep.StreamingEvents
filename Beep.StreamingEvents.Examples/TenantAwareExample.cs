// ============================================================================
// Beep Streaming — Tenant-Aware Broker Adapter Example
// ============================================================================
// Demonstrates TenantAwareBrokerAdapter for multi-tenant stream isolation:
//   - Topic name rewriting (logical → physical tenant-scoped names)
//   - Per-tenant rate limiting (token-bucket)
//   - Tenant suspension / reactivation
//   - x-tenant-id header stamping
// Pair with: tenant-aware.properties

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Examples
{
    public static class TenantAwareExample
    {
        /// <summary>
        /// Shows multi-tenant isolation using TenantAwareBrokerAdapter.
        /// </summary>
        public static async Task RunAsync(CancellationToken ct = default)
        {
            Console.WriteLine("=== Tenant-Aware Broker Adapter Example ===\n");

            // ── 1. Create infrastructure ──────────────────────────────────────
            var innerBroker = new InMemoryBrokerAdapter();

            // Topic resolver: prefix-based (e.g., "acme.orders" for tenant "acme")
            var resolver = new PrefixTenantTopicResolver(separator: ".");

            // Tenant registry: manage tenant lifecycle and quotas
            var registry = new InMemoryTenantRegistry();

            // ── 2. Register tenants ───────────────────────────────────────────
            await registry.RegisterAsync(new TenantStreamContext
            {
                TenantId = "acme",
                TenantName = "Acme Corp",
                IsActive = true,
                Quota = new TenantQuotaPolicy
                {
                    MaxPublishRatePerSecond = 100,
                    MaxTopicsAllowed = 10,
                    MessageSizeLimitBytes = 1_048_576  // 1 MB
                }
            }, ct);

            await registry.RegisterAsync(new TenantStreamContext
            {
                TenantId = "globex",
                TenantName = "Globex Corporation",
                IsActive = true,
                Quota = TenantQuotaPolicy.Default
            }, ct);

            Console.WriteLine("  Registered tenants: acme, globex");

            // ── 3. Create tenant-aware adapter ────────────────────────────────
            var tenantAdapter = new TenantAwareBrokerAdapter(
                innerBroker,
                resolver,
                registry);

            Console.WriteLine($"  Broker type: {tenantAdapter.BrokerType}\n");

            // ── 4. Connect and create topics ──────────────────────────────────
            await tenantAdapter.ConnectAsync(ct);

            // Ensure physical topics for each tenant
            // The adapter auto-resolves: "acme" + "orders" → "acme.orders"
            await innerBroker.EnsureTopicAsync(new TopicDescriptor
            {
                TopicName = "acme.orders",
                PartitionCount = 2
            }, ct);

            await innerBroker.EnsureTopicAsync(new TopicDescriptor
            {
                TopicName = "globex.orders",
                PartitionCount = 2
            }, ct);

            Console.WriteLine("  Topics created: acme.orders, globex.orders");

            // ── 5. Publish as tenant "acme" ───────────────────────────────────
            Console.WriteLine("\n  Publishing as tenant 'acme'...");

            for (int i = 1; i <= 3; i++)
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(
                    new { OrderId = i, Product = $"Widget-{i}", Total = i * 29.99 });

                var result = await tenantAdapter.PublishAsync(new BrokerPublishRequest
                {
                    Topic = "orders",  // logical name — adapter prepends "acme."
                    EventId = $"acme-order-{i}",
                    PartitionKey = $"cust-{i}",
                    PayloadBytes = payload,
                    ContentType = "application/json",
                    Headers = new Dictionary<string, string>
                    {
                        [StreamHeaderNames.TenantId] = "acme"
                    }
                }, ct);

                Console.WriteLine($"    Published acme-order-{i}: success={result.Success}");
            }

            // ── 6. Publish as tenant "globex" ─────────────────────────────────
            Console.WriteLine("\n  Publishing as tenant 'globex'...");

            for (int i = 1; i <= 2; i++)
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(
                    new { OrderId = 100 + i, Product = $"Gadget-{i}" });

                var result = await tenantAdapter.PublishAsync(new BrokerPublishRequest
                {
                    Topic = "orders",
                    EventId = $"globex-order-{i}",
                    PayloadBytes = payload,
                    ContentType = "application/json",
                    Headers = new Dictionary<string, string>
                    {
                        [StreamHeaderNames.TenantId] = "globex"
                    }
                }, ct);

                Console.WriteLine($"    Published globex-order-{i}: success={result.Success}");
            }

            // ── 7. Verify tenant-scoped topics exist ──────────────────────────
            Console.WriteLine("\n  Topic verification:");
            Console.WriteLine($"    acme.orders exists   : {await innerBroker.TopicExistsAsync("acme.orders", ct)}");
            Console.WriteLine($"    globex.orders exists : {await innerBroker.TopicExistsAsync("globex.orders", ct)}");

            // ── 8. Suspend a tenant ───────────────────────────────────────────
            Console.WriteLine("\n  Suspending tenant 'acme'...");
            await registry.SuspendAsync("acme", "Payment overdue", ct);

            var acmeCtx = await registry.GetAsync("acme", ct);
            Console.WriteLine($"    acme.IsActive        : {acmeCtx?.IsActive}");
            Console.WriteLine($"    acme.SuspensionReason: {acmeCtx?.SuspensionReason}");

            // Attempt to publish as suspended tenant → should throw
            Console.WriteLine("\n  Attempting to publish as suspended 'acme'...");
            try
            {
                await tenantAdapter.PublishAsync(new BrokerPublishRequest
                {
                    Topic = "orders",
                    EventId = "acme-blocked",
                    PayloadBytes = Array.Empty<byte>(),
                    ContentType = "application/json",
                    Headers = new Dictionary<string, string>
                    {
                        [StreamHeaderNames.TenantId] = "acme"
                    }
                }, ct);
            }
            catch (TenantSuspendedException ex)
            {
                Console.WriteLine($"    ❌ TenantSuspendedException: {ex.Message}");
            }

            // ── 9. Reactivate tenant ──────────────────────────────────────────
            Console.WriteLine("\n  Reactivating tenant 'acme'...");
            await registry.ActivateAsync("acme", ct);

            var reactivated = await registry.GetAsync("acme", ct);
            Console.WriteLine($"    acme.IsActive: {reactivated?.IsActive}");

            // Publish should work again
            var recoveryResult = await tenantAdapter.PublishAsync(new BrokerPublishRequest
            {
                Topic = "orders",
                EventId = "acme-recovery-1",
                PayloadBytes = JsonSerializer.SerializeToUtf8Bytes(new { Status = "reactivated" }),
                ContentType = "application/json",
                Headers = new Dictionary<string, string>
                {
                    [StreamHeaderNames.TenantId] = "acme"
                }
            }, ct);
            Console.WriteLine($"    Published after reactivation: {recoveryResult.Success}");

            // ── 10. List active tenants ───────────────────────────────────────
            var activeTenants = await registry.ListActiveAsync(ct);
            Console.WriteLine($"\n  Active tenants: {activeTenants.Count}");
            foreach (var t in activeTenants)
                Console.WriteLine($"    - {t.TenantId} ({t.TenantName})");

            // ── 11. Topic resolver inspection ─────────────────────────────────
            var acmeTopics = resolver.GetTopicsForTenant("acme");
            Console.WriteLine($"\n  Physical topics for 'acme': {string.Join(", ", acmeTopics)}");

            // ── 12. Cleanup ───────────────────────────────────────────────────
            await tenantAdapter.DisconnectAsync(ct);
            innerBroker.Dispose();

            Console.WriteLine("\n=== Tenant-Aware Example Complete ===\n");
        }
    }
}
