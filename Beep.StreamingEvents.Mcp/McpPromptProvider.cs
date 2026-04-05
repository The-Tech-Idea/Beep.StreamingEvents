// ───────────────────────────────────────────────────────────────────────
//  Beep.StreamingEvents — Phase 11 · MCP Prompt Provider
//  Pre-built prompt templates for common streaming tasks that AI agents
//  can use as starting points.
// ───────────────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Mcp;

/// <summary>
/// Provides pre-built MCP prompt templates that guide AI agents through common
/// streaming operations such as topic analysis, DLQ debugging, and capacity planning.
/// </summary>
public sealed class McpPromptProvider
{
    private readonly IStreamingAdminService _admin;
    private readonly Dictionary<string, McpPromptEntry> _prompts = new(StringComparer.OrdinalIgnoreCase);

    public McpPromptProvider(IStreamingAdminService admin)
    {
        ArgumentNullException.ThrowIfNull(admin);
        _admin = admin;
        RegisterAll();
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Public API
    // ═══════════════════════════════════════════════════════════════════

    public IReadOnlyList<McpPrompt> ListPrompts()
        => _prompts.Values.Select(e => e.Schema).ToList().AsReadOnly();

    public bool HasPrompt(string name)
        => _prompts.ContainsKey(name);

    public async Task<McpPromptGetResult> GetPromptAsync(
        string name,
        Dictionary<string, string>? arguments,
        CancellationToken ct = default)
    {
        if (!_prompts.TryGetValue(name, out var entry))
            return new McpPromptGetResult
            {
                Description = "Unknown prompt.",
                Messages = new List<McpPromptMessage>
                {
                    new() { Role = "user", Content = McpContent.TextContent($"Unknown prompt: '{name}'.") }
                }
            };

        return await entry.Generator(arguments ?? new(), ct).ConfigureAwait(false);
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Registration
    // ═══════════════════════════════════════════════════════════════════

    private delegate Task<McpPromptGetResult> PromptGenerator(
        Dictionary<string, string> args, CancellationToken ct);

    private sealed record McpPromptEntry(McpPrompt Schema, PromptGenerator Generator);

    private void RegisterAll()
    {
        // ── analyze-topic ─────────────────────────────────────────────
        RegisterPrompt(
            "analyze-topic",
            "Analyze a topic's health, throughput, consumer lag, and partition distribution",
            new List<McpPromptArgument>
            {
                new() { Name = "topic", Description = "Topic name to analyze", Required = true }
            },
            async (args, ct) =>
            {
                var topic = args.GetValueOrDefault("topic") ?? "unknown";
                var sb = new StringBuilder();

                sb.AppendLine($"Please analyze the health and performance of the '{topic}' topic.");
                sb.AppendLine();

                // Fetch topic detail
                var topicResult = await _admin.GetTopicDetailAsync(topic, ct).ConfigureAwait(false);
                if (topicResult.IsSuccess && topicResult.Value is not null)
                {
                    var t = topicResult.Value;
                    sb.AppendLine("## Topic Details");
                    sb.AppendLine($"- **Partitions**: {t.PartitionCount}");
                    sb.AppendLine($"- **Messages**: {t.MessageCount:N0}");
                    sb.AppendLine($"- **Size**: {t.TotalSizeBytes:N0} bytes");
                    sb.AppendLine($"- **Internal**: {t.IsInternal}");
                    sb.AppendLine();
                }

                // Fetch metrics
                var metricsResult = await _admin.GetCurrentMetricsAsync(ct).ConfigureAwait(false);
                if (metricsResult.IsSuccess && metricsResult.Value is not null)
                {
                    sb.AppendLine("## Current System Metrics");
                    foreach (var m in metricsResult.Value.Take(10))
                        sb.AppendLine($"- **{m.Name}**: {m.Value} {m.Unit}");
                    sb.AppendLine();
                }

                sb.AppendLine("## Analysis Requested");
                sb.AppendLine("1. Is this topic healthy? Any partition imbalance?");
                sb.AppendLine("2. What is the current throughput and is it within expected range?");
                sb.AppendLine("3. Are there any consumer groups falling behind (high lag)?");
                sb.AppendLine("4. Recommendations for optimization.");

                return PromptResult(
                    $"Analyze topic '{topic}' health and performance",
                    sb.ToString());
            });

        // ── debug-dlq ─────────────────────────────────────────────────
        RegisterPrompt(
            "debug-dlq",
            "Investigate dead-letter queue entries to find root cause of message failures",
            null,
            async (args, ct) =>
            {
                var sb = new StringBuilder();
                sb.AppendLine("Please investigate the dead-letter queue entries and help identify failure patterns.");
                sb.AppendLine();

                var dlqResult = await _admin.GetDlqEntriesAsync("__dlq", new PaginationRequest { Page = 1, PageSize = 20 }, ct)
                    .ConfigureAwait(false);
                if (dlqResult.IsSuccess && dlqResult.Value is not null)
                {
                    sb.AppendLine($"## DLQ Summary: {dlqResult.Value.TotalCount} total entries");
                    sb.AppendLine($"Showing first {dlqResult.Value.Items.Count} entries.");
                    sb.AppendLine();
                }

                sb.AppendLine("## Analysis Requested");
                sb.AppendLine("1. What are the most common failure reasons?");
                sb.AppendLine("2. Are failures clustered by topic, consumer group, or time window?");
                sb.AppendLine("3. Which entries are safe to reprocess and which should be discarded?");
                sb.AppendLine("4. What changes would prevent these failures?");

                return PromptResult("Investigate DLQ entries and failure patterns", sb.ToString());
            });

        // ── optimize-consumer ─────────────────────────────────────────
        RegisterPrompt(
            "optimize-consumer",
            "Suggest optimizations for consumer group lag, throughput, and configuration",
            new List<McpPromptArgument>
            {
                new() { Name = "groupId", Description = "Consumer group ID to optimize", Required = true }
            },
            async (args, ct) =>
            {
                var groupId = args.GetValueOrDefault("groupId") ?? "unknown";
                var sb = new StringBuilder();

                sb.AppendLine($"Please analyze and optimize consumer group '{groupId}'.");
                sb.AppendLine();

                var groupResult = await _admin.GetConsumerGroupDetailAsync(groupId, ct).ConfigureAwait(false);
                if (groupResult.IsSuccess && groupResult.Value is not null)
                {
                    var g = groupResult.Value;
                    sb.AppendLine("## Consumer Group Details");
                    sb.AppendLine($"- **State**: {g.State}");
                    sb.AppendLine($"- **Members**: {g.MemberCount}");
                    sb.AppendLine($"- **Total Lag**: {g.TotalLag:N0}");
                    sb.AppendLine();

                    if (g.PartitionLags is { Count: > 0 })
                    {
                        sb.AppendLine("## Partition Lag Details");
                        foreach (var lag in g.PartitionLags.Take(10))
                            sb.AppendLine($"- {lag.Topic}[{lag.Partition}]: lag={lag.Lag}, offset={lag.CurrentOffset}/{lag.EndOffset}");
                        sb.AppendLine();
                    }
                }

                sb.AppendLine("## Optimization Requested");
                sb.AppendLine("1. Is the consumer group keeping up with producers?");
                sb.AppendLine("2. Should the number of consumers be scaled up?");
                sb.AppendLine("3. Are partitions evenly distributed across members?");
                sb.AppendLine("4. Specific configuration changes to improve throughput.");

                return PromptResult($"Optimize consumer group '{groupId}'", sb.ToString());
            });

        // ── capacity-plan ─────────────────────────────────────────────
        RegisterPrompt(
            "capacity-plan",
            "Estimate storage and throughput needs based on current usage patterns",
            null,
            async (args, ct) =>
            {
                var sb = new StringBuilder();
                sb.AppendLine("Please help plan capacity based on current usage.");
                sb.AppendLine();

                // Fetch cluster summary
                var clusterResult = await _admin.GetClusterSummaryAsync(ct).ConfigureAwait(false);
                if (clusterResult.IsSuccess && clusterResult.Value is not null)
                {
                    sb.AppendLine("## Cluster Overview");
                    sb.AppendLine($"- **Node Count**: {clusterResult.Value.NodeCount}");
                    sb.AppendLine($"- **Topic Count**: {clusterResult.Value.TopicCount}");
                    sb.AppendLine($"- **Total Partitions**: {clusterResult.Value.TotalPartitions}");
                    sb.AppendLine();
                }

                // Fetch metrics
                var metricsResult = await _admin.GetCurrentMetricsAsync(ct).ConfigureAwait(false);
                if (metricsResult.IsSuccess && metricsResult.Value is not null)
                {
                    sb.AppendLine("## Current Metrics");
                    foreach (var m in metricsResult.Value.Take(15))
                        sb.AppendLine($"- **{m.Name}**: {m.Value} {m.Unit}");
                    sb.AppendLine();
                }

                sb.AppendLine("## Capacity Planning Requested");
                sb.AppendLine("1. Estimate daily/monthly storage growth based on current throughput.");
                sb.AppendLine("2. Identify topics consuming the most storage.");
                sb.AppendLine("3. Recommend retention settings to balance cost and availability.");
                sb.AppendLine("4. Predict when current capacity will be exhausted.");
                sb.AppendLine("5. Suggest scaling actions (add partitions, nodes, or adjust retention).");

                return PromptResult("Capacity planning based on current usage", sb.ToString());
            });
    }

    private void RegisterPrompt(
        string name, string description,
        List<McpPromptArgument>? arguments,
        PromptGenerator generator)
    {
        var prompt = new McpPrompt { Name = name, Description = description, Arguments = arguments };
        _prompts[name] = new McpPromptEntry(prompt, generator);
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Helpers
    // ═══════════════════════════════════════════════════════════════════

    private static McpPromptGetResult PromptResult(string description, string userMessage)
        => new()
        {
            Description = description,
            Messages = new List<McpPromptMessage>
            {
                new()
                {
                    Role    = "user",
                    Content = McpContent.TextContent(userMessage)
                }
            }
        };
}
