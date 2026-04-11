// ============================================================================
// Example: Rate Limiting & Quotas — Token Bucket, Tenant Quotas
// ============================================================================
// Demonstrates the IStreamRateLimiter with token-bucket algorithm, per-tenant
// quota enforcement (hard/soft), and usage tracking.
//
// Key classes: TokenBucketRateLimiter, RateLimitConfig, QuotaEnforcementService,
//              TenantQuota, TenantUsage, QuotaCheckResult
//
// Config file: rate-limiting.properties
// ============================================================================

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.RateLimiting;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class RateLimitingExample
    {
        public static async Task RunAsync()
        {
            Console.WriteLine("=== Rate Limiting & Quotas Example ===\n");

            // ── 1. Token-bucket rate limiter ──────────────────────────────────
            Console.WriteLine("--- Token Bucket Rate Limiter ---");
            var rateLimiter = new TokenBucketRateLimiter();

            // Configure per-client limits
            rateLimiter.SetConfig("service-A", "orders", new RateLimitConfig
            {
                MaxMessagesPerSecond = 100,
                MaxBytesPerSecond = 1_048_576, // 1 MB/s
                BurstMultiplier = 1.5,
                WindowSizeSeconds = 1
            });

            rateLimiter.SetConfig("service-B", "events", new RateLimitConfig
            {
                MaxMessagesPerSecond = 50,
                BurstMultiplier = 2.0
            });

            Console.WriteLine("  Configured rate limits for service-A (100 msg/s) and service-B (50 msg/s)\n");

            // Test rate limit checks
            Console.WriteLine("--- Rate Limit Checks ---");
            for (int i = 0; i < 5; i++)
            {
                var result = await rateLimiter.TryAcquireAsync(
                    clientId: "service-A",
                    topic: "orders",
                    messageCount: 10,
                    byteCount: 1024);

                Console.WriteLine($"  Batch {i + 1}: Allowed={result.Allowed}, " +
                                  $"Remaining={result.RemainingTokens}");
            }

            // Exceed the limit
            var denied = await rateLimiter.TryAcquireAsync(
                clientId: "service-B",
                topic: "events",
                messageCount: 200, // Over the limit
                byteCount: 204800);

            Console.WriteLine($"\n  Over-limit request: Allowed={denied.Allowed}, " +
                              $"RetryAfter={denied.RetryAfter.TotalMilliseconds}ms\n");

            // Remove a config
            rateLimiter.RemoveConfig("service-B", "events");
            Console.WriteLine("  Removed rate limit for service-B/events\n");

            // ── 2. Quota enforcement service ──────────────────────────────────
            Console.WriteLine("--- Quota Enforcement Service ---");
            var quotaService = new QuotaEnforcementService();

            // Subscribe to soft limit breaches
            quotaService.OnSoftLimitBreached += (tenantId, resource, message) =>
                Console.WriteLine($"  [Soft Breach] Tenant={tenantId}, Resource={resource}, Message={message}");

            // Set tenant quotas
            quotaService.SetQuota(new TenantQuota
            {
                TenantId = "tenant-acme",
                MaxTopics = 50,
                MaxPartitionsPerTopic = 12,
                MaxStorageBytes = 10L * 1024 * 1024 * 1024, // 10 GB
                MaxMessagesPerSecond = 5000,
                MaxConsumerGroups = 20,
                Enforcement = QuotaEnforcement.Hard
            });

            quotaService.SetQuota(new TenantQuota
            {
                TenantId = "tenant-startup",
                MaxTopics = 10,
                MaxStorageBytes = 1L * 1024 * 1024 * 1024, // 1 GB
                MaxMessagesPerSecond = 500,
                MaxConsumerGroups = 5,
                Enforcement = QuotaEnforcement.Soft
            });

            Console.WriteLine("  Set quotas for tenant-acme (Hard) and tenant-startup (Soft)\n");

            // Report usage
            quotaService.ReportTopicCount("tenant-acme", 30);
            quotaService.ReportStorageBytes("tenant-acme", 4L * 1024 * 1024 * 1024);
            quotaService.ReportConsumerGroupCount("tenant-acme", 12);

            quotaService.ReportTopicCount("tenant-startup", 9);
            quotaService.ReportStorageBytes("tenant-startup", 900L * 1024 * 1024);

            // Check quota availability
            Console.WriteLine("--- Quota Checks ---");
            var topicCheck = quotaService.CheckTopicCreation("tenant-acme");
            Console.WriteLine($"  tenant-acme create topic: Allowed={topicCheck.Allowed}");

            for (int i = 0; i < 25; i++)
                quotaService.RecordMessagePublished("tenant-acme");

            var publishCheck = quotaService.CheckPublish("tenant-acme", additionalBytes: 1024);
            Console.WriteLine($"  tenant-acme publish capacity check: Allowed={publishCheck.Allowed}");

            var cgCheck = quotaService.CheckConsumerGroupCreation("tenant-acme");
            Console.WriteLine($"  tenant-acme create consumer group: Allowed={cgCheck.Allowed}\n");

            // Soft enforcement still allows the operation but raises a warning.
            quotaService.ReportTopicCount("tenant-startup", 10); // At limit
            var startupTopicCheck = quotaService.CheckTopicCreation("tenant-startup");
            Console.WriteLine($"  tenant-startup create topic (at limit): Allowed={startupTopicCheck.Allowed}, " +
                              $"Enforcement={startupTopicCheck.Enforcement}");
            if (!string.IsNullOrWhiteSpace(startupTopicCheck.Message))
                Console.WriteLine($"    Detail: {startupTopicCheck.Message}\n");

            quotaService.ReportTopicCount("tenant-acme", 50); // Hard limit
            var hardTopicCheck = quotaService.CheckTopicCreation("tenant-acme");
            Console.WriteLine($"  tenant-acme create topic (hard limit): Allowed={hardTopicCheck.Allowed}, " +
                              $"Enforcement={hardTopicCheck.Enforcement}");
            if (!hardTopicCheck.Allowed)
                Console.WriteLine($"    Detail: {hardTopicCheck.Message}\n");

            // ── 3. View usage ─────────────────────────────────────────────────
            Console.WriteLine("--- Tenant Usage ---");
            var acmeUsage = quotaService.GetUsage("tenant-acme");
            Console.WriteLine($"  tenant-acme:");
            Console.WriteLine($"    Topics:      {acmeUsage.TopicCount}");
            Console.WriteLine($"    Storage:     {acmeUsage.StorageBytes / (1024 * 1024)} MB");
            Console.WriteLine($"    ConsumerGrp: {acmeUsage.ConsumerGroupCount}");
            foreach (var pct in acmeUsage.UsagePercentages)
                Console.WriteLine($"    {pct.Key}: {pct.Value:F0}%");

            Console.WriteLine();

            // List all quotas
            Console.WriteLine("--- List Quotas ---");
            foreach (var quota in quotaService.ListQuotas())
            {
                Console.WriteLine($"  {quota.TenantId}: MaxTopics={quota.MaxTopics}, " +
                                  $"MaxStorage={quota.MaxStorageBytes / (1024 * 1024 * 1024)} GB, " +
                                  $"Enforcement={quota.Enforcement}");
            }

            // Remove a quota
            quotaService.RemoveQuota("tenant-startup");
            Console.WriteLine($"\n  Removed tenant-startup quota. Remaining: {quotaService.ListQuotas().Count}");

            Console.WriteLine("\n=== Rate Limiting & Quotas Example Complete ===");
        }
    }
}
