// ───────────────────────────────────────────────────────────────────────
//  Beep.StreamingEvents — Phase 11 · MCP Resource Provider
//  Exposes streaming engine data as read-only MCP resources that AI
//  agents can browse and reference.
// ───────────────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Mcp;

/// <summary>
/// Serves MCP resources — read-only data about the streaming engine that AI agents
/// can reference (topic definitions, schemas, metrics, consumer groups, KV data).
/// </summary>
public sealed class McpResourceProvider
{
    private readonly IStreamingAdminService _admin;

    private static readonly JsonSerializerOptions s_json = new()
    {
        PropertyNamingPolicy   = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        WriteIndented          = true
    };

    public McpResourceProvider(IStreamingAdminService admin)
    {
        ArgumentNullException.ThrowIfNull(admin);
        _admin = admin;
    }

    // ═══════════════════════════════════════════════════════════════════
    //  List available resources (static catalog)
    // ═══════════════════════════════════════════════════════════════════

    public IReadOnlyList<McpResource> ListResources()
    {
        return new List<McpResource>
        {
            new()
            {
                Uri         = "beep://topics",
                Name        = "Topics",
                Description = "List of all topics with summary information",
                MimeType    = "application/json"
            },
            new()
            {
                Uri         = "beep://schemas",
                Name        = "Schemas",
                Description = "Schema catalog — all registered schemas",
                MimeType    = "application/json"
            },
            new()
            {
                Uri         = "beep://metrics",
                Name        = "Metrics",
                Description = "Current system metrics snapshot",
                MimeType    = "application/json"
            },
            new()
            {
                Uri         = "beep://health",
                Name        = "Health",
                Description = "Cluster health and node status",
                MimeType    = "application/json"
            },
            new()
            {
                Uri         = "beep://consumers",
                Name        = "Consumer Groups",
                Description = "All consumer groups with state and lag summary",
                MimeType    = "application/json"
            },
            new()
            {
                Uri         = "beep://continuous-queries",
                Name        = "Continuous Queries",
                Description = "Active BeepQL streams and materialized views",
                MimeType    = "application/json"
            }
        };
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Read a resource by URI
    // ═══════════════════════════════════════════════════════════════════

    public async Task<McpResourceReadResult> ReadAsync(string uri, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(uri);

        // Normalise — strip trailing slash, lower-case for matching
        var normalised = uri.TrimEnd('/');

        // ── Static collection resources ───────────────────────────────
        if (normalised.Equals("beep://topics", StringComparison.OrdinalIgnoreCase))
            return await ReadTopicsAsync(ct).ConfigureAwait(false);

        if (normalised.Equals("beep://schemas", StringComparison.OrdinalIgnoreCase))
            return await ReadSchemasAsync(ct).ConfigureAwait(false);

        if (normalised.Equals("beep://metrics", StringComparison.OrdinalIgnoreCase))
            return await ReadMetricsAsync(ct).ConfigureAwait(false);

        if (normalised.Equals("beep://health", StringComparison.OrdinalIgnoreCase))
            return await ReadHealthAsync(ct).ConfigureAwait(false);

        if (normalised.Equals("beep://consumers", StringComparison.OrdinalIgnoreCase))
            return await ReadConsumersAsync(ct).ConfigureAwait(false);

        if (normalised.Equals("beep://continuous-queries", StringComparison.OrdinalIgnoreCase))
            return await ReadContinuousQueriesAsync(ct).ConfigureAwait(false);

        // ── Parameterised resources ───────────────────────────────────
        const string topicPrefix  = "beep://topics/";
        const string schemaPrefix = "beep://schemas/";
        const string kvPrefix     = "beep://kv/";

        if (normalised.StartsWith(topicPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var name = normalised.Substring(topicPrefix.Length);
            return await ReadTopicDetailAsync(name, ct).ConfigureAwait(false);
        }

        if (normalised.StartsWith(schemaPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var subject = normalised.Substring(schemaPrefix.Length);
            return await ReadSchemaDetailAsync(subject, ct).ConfigureAwait(false);
        }

        if (normalised.StartsWith(kvPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var bucket = normalised.Substring(kvPrefix.Length);
            return await ReadKvBucketAsync(bucket, ct).ConfigureAwait(false);
        }

        return ErrorResource(uri, $"Unknown resource URI: {uri}");
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Individual resource readers
    // ═══════════════════════════════════════════════════════════════════

    private async Task<McpResourceReadResult> ReadTopicsAsync(CancellationToken ct)
    {
        var result = await _admin.GetTopicsAsync(new PaginationRequest { Page = 1, PageSize = 1000 }, null, ct)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? JsonResource("beep://topics", result.Value!)
            : ErrorResource("beep://topics", result.ErrorMessage ?? "Failed to read topics.");
    }

    private async Task<McpResourceReadResult> ReadTopicDetailAsync(string name, CancellationToken ct)
    {
        var uri    = $"beep://topics/{name}";
        var result = await _admin.GetTopicDetailAsync(name, ct).ConfigureAwait(false);
        return result.IsSuccess
            ? JsonResource(uri, result.Value!)
            : ErrorResource(uri, result.ErrorMessage ?? "Topic not found.");
    }

    private async Task<McpResourceReadResult> ReadSchemasAsync(CancellationToken ct)
    {
        var result = await _admin.GetSchemasAsync(new PaginationRequest { Page = 1, PageSize = 1000 }, ct)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? JsonResource("beep://schemas", result.Value!)
            : ErrorResource("beep://schemas", result.ErrorMessage ?? "Failed to read schemas.");
    }

    private async Task<McpResourceReadResult> ReadSchemaDetailAsync(string subject, CancellationToken ct)
    {
        var uri    = $"beep://schemas/{subject}";
        var result = await _admin.GetSchemaDetailAsync(subject, ct).ConfigureAwait(false);
        return result.IsSuccess
            ? JsonResource(uri, result.Value!)
            : ErrorResource(uri, result.ErrorMessage ?? "Schema not found.");
    }

    private async Task<McpResourceReadResult> ReadMetricsAsync(CancellationToken ct)
    {
        var result = await _admin.GetCurrentMetricsAsync(ct).ConfigureAwait(false);
        return result.IsSuccess
            ? JsonResource("beep://metrics", result.Value!)
            : ErrorResource("beep://metrics", result.ErrorMessage ?? "Failed to read metrics.");
    }

    private async Task<McpResourceReadResult> ReadHealthAsync(CancellationToken ct)
    {
        var result = await _admin.GetClusterSummaryAsync(ct).ConfigureAwait(false);
        return result.IsSuccess
            ? JsonResource("beep://health", result.Value!)
            : ErrorResource("beep://health", result.ErrorMessage ?? "Failed to read health.");
    }

    private async Task<McpResourceReadResult> ReadConsumersAsync(CancellationToken ct)
    {
        var result = await _admin.GetConsumerGroupsAsync(new PaginationRequest { Page = 1, PageSize = 1000 }, ct)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? JsonResource("beep://consumers", result.Value!)
            : ErrorResource("beep://consumers", result.ErrorMessage ?? "Failed to read consumer groups.");
    }

    private async Task<McpResourceReadResult> ReadContinuousQueriesAsync(CancellationToken ct)
    {
        var result = await _admin.ListContinuousQueriesAsync(ct).ConfigureAwait(false);
        return result.IsSuccess
            ? JsonResource("beep://continuous-queries", result.Value!)
            : ErrorResource("beep://continuous-queries", result.ErrorMessage ?? "Failed to read continuous queries.");
    }

    private async Task<McpResourceReadResult> ReadKvBucketAsync(string bucket, CancellationToken ct)
    {
        var uri    = $"beep://kv/{bucket}";
        var result = await _admin.GetKvBucketStatusAsync(bucket, ct).ConfigureAwait(false);
        return result.IsSuccess
            ? JsonResource(uri, result.Value!)
            : ErrorResource(uri, result.ErrorMessage ?? "KV bucket not found.");
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Helpers
    // ═══════════════════════════════════════════════════════════════════

    private static McpResourceReadResult JsonResource(string uri, object data)
        => new()
        {
            Contents = new List<McpResourceContent>
            {
                new()
                {
                    Uri      = uri,
                    MimeType = "application/json",
                    Text     = JsonSerializer.Serialize(data, s_json)
                }
            }
        };

    private static McpResourceReadResult ErrorResource(string uri, string message)
        => new()
        {
            Contents = new List<McpResourceContent>
            {
                new()
                {
                    Uri      = uri,
                    MimeType = "text/plain",
                    Text     = message
                }
            }
        };
}
