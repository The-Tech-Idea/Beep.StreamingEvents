// ───────────────────────────────────────────────────────────────────────
//  Beep.StreamingEvents — Phase 11 · MCP Tool Registry
//  Registers all MCP-callable tools and dispatches invocations to the
//  underlying IStreamingAdminService.
// ───────────────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using StreamIdentity = TheTechIdea.Beep.StreamandEvents.Security.StreamIdentity;

namespace TheTechIdea.Beep.StreamandEvents.Mcp;

/// <summary>Scope required to invoke an MCP tool.  AR-3 (P7-05).</summary>
public enum McpToolScope
{
    /// <summary>Tool only reads state; any authenticated caller may invoke it.</summary>
    Read,
    /// <summary>Tool mutates state; caller must hold the <c>mcp:write</c> scope.</summary>
    Write
}

/// <summary>
/// Defines, enumerates and invokes MCP tools that wrap the streaming admin service.
/// </summary>
/// <remarks>
/// <para><b>P7-05 G-9 – BeepQL injection:</b> The <c>query_stream</c> tool passes the
/// caller-supplied <c>ql</c> string directly to
/// <see cref="IStreamingAdminService.ExecuteQueryAsync"/>.  If the admin service executes
/// BeepQL without parameterisation, callers can inject arbitrary queries.  The NL-query tool
/// mitigates prompt-injection with pattern checks, but the raw query tool does not.</para>
/// </remarks>
public sealed class McpToolRegistry
{
    private readonly IStreamingAdminService _admin;
    private readonly IMcpAdminService?      _mcpAdmin;
    private readonly Dictionary<string, McpToolEntry> _tools = new(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions s_json = new()
    {
        PropertyNamingPolicy        = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition      = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        WriteIndented               = false
    };

    /// <summary>
    /// Maximum allowed byte size for the <c>produce_message.value</c> payload.
    /// Default is 1 MiB (1,048,576 bytes).  AR-6 (P7-05).
    /// </summary>
    public int MaxProduceValueBytes { get; set; } = 1 * 1024 * 1024;

    public McpToolRegistry(IStreamingAdminService admin, IMcpAdminService? mcpAdmin = null)
    {
        ArgumentNullException.ThrowIfNull(admin);
        _admin    = admin;
        _mcpAdmin = mcpAdmin;
        RegisterAll();
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Public API
    // ═══════════════════════════════════════════════════════════════════

    public IReadOnlyList<McpTool> ListTools()
        => _tools.Values.Select(e => e.Schema).ToList().AsReadOnly();

    public bool HasTool(string name)
        => _tools.ContainsKey(name);

    public async Task<McpToolCallResult> InvokeAsync(
        string name,
        Dictionary<string, JsonElement>? arguments,
        CancellationToken ct = default)
        => await InvokeAsync(name, arguments, caller: null, ct).ConfigureAwait(false);

    /// <summary>
    /// Invokes a tool with optional caller identity for scope enforcement.
    /// AR-3 (P7-05): write-scoped tools require the caller to hold <c>mcp:write</c>.
    /// </summary>
    public async Task<McpToolCallResult> InvokeAsync(
        string name,
        Dictionary<string, JsonElement>? arguments,
        StreamIdentity? caller,
        CancellationToken ct = default)
    {
        if (!_tools.TryGetValue(name, out var entry))
            return ErrorResult($"Unknown tool '{name}'.");

        // AR-3 (P7-05): enforce write scope on mutating tools.
        if (entry.RequiredScope == McpToolScope.Write &&
            (caller == null || !caller.HasScope("mcp:write")))
        {
            return ErrorResult("Insufficient scope. 'mcp:write' is required for this tool.");
        }

        try
        {
            return await entry.Handler(arguments ?? new(), ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return ErrorResult($"Tool '{name}' failed: {ex.Message}");
        }
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Registration
    // ═══════════════════════════════════════════════════════════════════

    private void RegisterAll()
    {
        // ── Query ─────────────────────────────────────────────────────
        Register("query_stream", "Execute a BeepQL query against streams and materialized views",
            Schema(Prop("ql", "string", "The BeepQL query to execute", required: true)),
            async (args, ct) =>
            {
                var ql = GetString(args, "ql");
                var result = await _admin.ExecuteQueryAsync(ql, ct).ConfigureAwait(false);
                return ToResult(result);
            });

        Register("explain_query", "Show the execution plan for a BeepQL query",
            Schema(Prop("ql", "string", "The BeepQL query to explain", required: true)),
            async (args, ct) =>
            {
                var ql = GetString(args, "ql");
                var result = await _admin.ExplainQueryAsync(ql, ct).ConfigureAwait(false);
                return ToResult(result);
            });

        Register("natural_language_query", "Convert natural language to BeepQL and execute. Provide context about available topics and desired output.",
            Schema(
                Prop("question", "string", "Natural language question about your streaming data", required: true),
                Prop("context", "string", "Optional context (available topics, schemas, etc.)")
            ),
            async (args, ct) =>
            {
                var question = GetString(args, "question");
                var context  = GetStringOpt(args, "context");
                // Length caps
                if (question.Length > 2000)
                    return ErrorResult("Parameter 'question' exceeds maximum length of 2000 characters.");
                if (context != null && context.Length > 4000)
                    return ErrorResult("Parameter 'context' exceeds maximum length of 4000 characters.");
                // Injection-pattern filter
                foreach (var pat in new[] { "[INST]", "<|system|>", "<|im_start|>", "```" })
                    if (question.Contains(pat, StringComparison.OrdinalIgnoreCase) ||
                        (context?.Contains(pat, StringComparison.OrdinalIgnoreCase) ?? false))
                        return ErrorResult("Query contains disallowed pattern.");
                // Delegate to the NL query bridge method on the MCP admin service
                if (_mcpAdmin is null)
                    return ErrorResult("Natural language query requires an IMcpAdminService implementation.");
                var result = await _mcpAdmin.NaturalLanguageQueryAsync(question, context, ct).ConfigureAwait(false);
                return ToResult(result);
            });

        // ── Topic Inspect ─────────────────────────────────────────────
        Register("list_topics", "List all topics with summary information",
            Schema(
                Prop("search", "string", "Optional search filter on topic names"),
                Prop("page", "integer", "Page number (default: 1)"),
                Prop("pageSize", "integer", "Items per page (default: 25)")
            ),
            async (args, ct) =>
            {
                var search = GetStringOpt(args, "search");
                var page   = GetIntOpt(args, "page") ?? 1;
                var size   = GetIntOpt(args, "pageSize") ?? 25;
                var result = await _admin.GetTopicsAsync(new PaginationRequest { Page = page, PageSize = size }, search, ct).ConfigureAwait(false);
                return ToResult(result);
            });

        Register("describe_topic", "Get detailed information about a specific topic (partitions, schema, retention config)",
            Schema(Prop("topic", "string", "Topic name", required: true)),
            async (args, ct) =>
            {
                var topic = GetString(args, "topic");
                var result = await _admin.GetTopicDetailAsync(topic, ct).ConfigureAwait(false);
                return ToResult(result);
            });

        Register("create_topic", "Create a new topic with the specified configuration",
            Schema(
                Prop("topicName", "string", "Name for the new topic", required: true),
                Prop("partitionCount", "integer", "Number of partitions (omit to use the cluster default)"),
                Prop("replicationFactor", "integer", "Replication factor (omit to use the cluster default)"),
                Prop("retentionMs", "integer", "Message retention in milliseconds (omit to use the cluster default, <= 0 for infinite)"),
                Prop("isCompacted", "boolean", "Override cleanup policy to compact or delete; omit to use the cluster default")
            ),
            async (args, ct) =>
            {
                var vm = new TopicCreateViewModel
                {
                    TopicName         = GetString(args, "topicName"),
                    PartitionCount    = GetIntOpt(args, "partitionCount"),
                    ReplicationFactor = GetIntOpt(args, "replicationFactor"),
                    RetentionMs       = GetLongOpt(args, "retentionMs"),
                    IsCompacted       = GetBoolOpt(args, "isCompacted")
                };
                var result = await _admin.CreateTopicAsync(vm, ct).ConfigureAwait(false);
                return ToResult(result);
            }, McpToolScope.Write);

        // ── Messages ──────────────────────────────────────────────────
        Register("produce_message", "Publish a message to a topic",
            Schema(
                Prop("topic", "string", "Target topic name", required: true),
                Prop("value", "string", "Message payload (JSON string or plain text)", required: true),
                Prop("key", "string", "Optional message key for partitioning"),
                Prop("partitionId", "integer", "Optional specific partition")
            ),
            async (args, ct) =>
            {
                var value = GetString(args, "value");
                // AR-6 (P7-05): enforce payload size limit before hitting the broker.
                if (Encoding.UTF8.GetByteCount(value) > MaxProduceValueBytes)
                    return ErrorResult($"Payload exceeds maximum size of {MaxProduceValueBytes / 1024} KB.");

                var vm = new ProduceMessageViewModel
                {
                    Topic       = GetString(args, "topic"),
                    Value       = value,
                    Key         = GetStringOpt(args, "key"),
                    PartitionId = GetIntOpt(args, "partitionId")
                };
                var result = await _admin.ProduceMessageAsync(vm, ct).ConfigureAwait(false);
                return ToResult(result);
            }, McpToolScope.Write);

        Register("consume_messages", "Read messages from a topic, optionally filtered by offset/key",
            Schema(
                Prop("topic", "string", "Topic name to read from", required: true),
                Prop("fromOffset", "integer", "Starting offset (default: 0)"),
                Prop("pageSize", "integer", "Maximum number of messages to return (default: 10)"),
                Prop("keyFilter", "string", "Optional filter: only return messages matching this key")
            ),
            async (args, ct) =>
            {
                var topic  = GetString(args, "topic");
                var filter = new MessageFilterViewModel
                {
                    FromOffset = GetLongOpt(args, "fromOffset") ?? 0,
                    PageSize   = GetIntOpt(args, "pageSize") ?? 10,
                    KeyFilter  = GetStringOpt(args, "keyFilter")
                };
                var result = await _admin.GetMessagesAsync(topic, filter, ct).ConfigureAwait(false);
                return ToResult(result);
            });

        // ── Monitoring ────────────────────────────────────────────────
        Register("get_consumer_lag", "Get consumer group lag details for a specific group",
            Schema(Prop("groupId", "string", "Consumer group ID", required: true)),
            async (args, ct) =>
            {
                var groupId = GetString(args, "groupId");
                var result  = await _admin.GetConsumerGroupDetailAsync(groupId, ct).ConfigureAwait(false);
                return ToResult(result);
            });

        Register("get_metrics", "Get current system metrics snapshot (throughput, latency, storage)",
            Schema(),
            async (_, ct) =>
            {
                var result = await _admin.GetCurrentMetricsAsync(ct).ConfigureAwait(false);
                return ToResult(result);
            });

        Register("get_health", "Get cluster health status and node information",
            Schema(),
            async (_, ct) =>
            {
                var result = await _admin.GetClusterSummaryAsync(ct).ConfigureAwait(false);
                return ToResult(result);
            });

        // ── Consumer Groups ───────────────────────────────────────────
        Register("list_consumer_groups", "List all consumer groups with state and lag summary",
            Schema(
                Prop("page", "integer", "Page number (default: 1)"),
                Prop("pageSize", "integer", "Items per page (default: 25)")
            ),
            async (args, ct) =>
            {
                var page = GetIntOpt(args, "page") ?? 1;
                var size = GetIntOpt(args, "pageSize") ?? 25;
                var result = await _admin.GetConsumerGroupsAsync(new PaginationRequest { Page = page, PageSize = size }, ct).ConfigureAwait(false);
                return ToResult(result);
            });

        // ── DLQ ───────────────────────────────────────────────────────
        Register("search_dlq", "Search dead-letter queue entries for debugging failed messages",
            Schema(
                Prop("page", "integer", "Page number (default: 1)"),
                Prop("pageSize", "integer", "Items per page (default: 25)")
            ),
            async (args, ct) =>
            {
                var page = GetIntOpt(args, "page") ?? 1;
                var size = GetIntOpt(args, "pageSize") ?? 25;
                var result = await _admin.GetDlqEntriesAsync("__dlq", new PaginationRequest { Page = page, PageSize = size }, ct).ConfigureAwait(false);
                return ToResult(result);
            });

        // ── Schemas ───────────────────────────────────────────────────
        Register("describe_schema", "Get the schema definition for a subject",
            Schema(Prop("subject", "string", "Schema subject name", required: true)),
            async (args, ct) =>
            {
                var subject = GetString(args, "subject");
                var result  = await _admin.GetSchemaDetailAsync(subject, ct).ConfigureAwait(false);
                return ToResult(result);
            });

        // ── KV Store ──────────────────────────────────────────────────
        Register("kv_get", "Get a value from a KV store bucket by key",
            Schema(
                Prop("bucket", "string", "KV bucket name", required: true),
                Prop("key", "string", "Key to retrieve", required: true)
            ),
            async (args, ct) =>
            {
                var bucket = GetString(args, "bucket");
                var key    = GetString(args, "key");
                var result = await _admin.KvGetAsync(bucket, key, ct).ConfigureAwait(false);
                return ToResult(result);
            });

        Register("kv_put", "Set a value in a KV store bucket",
            Schema(
                Prop("bucket", "string", "KV bucket name", required: true),
                Prop("key", "string", "Key to set", required: true),
                Prop("value", "string", "Value (JSON string)", required: true)
            ),
            async (args, ct) =>
            {
                var bucket = GetString(args, "bucket");
                var key    = GetString(args, "key");
                var value  = GetString(args, "value");
                var result = await _admin.KvPutAsync(bucket, key, value, ct).ConfigureAwait(false);
                return ToResult(result);
            }, McpToolScope.Write);

        Register("kv_list", "List keys in a KV store bucket",
            Schema(Prop("bucket", "string", "KV bucket name", required: true)),
            async (args, ct) =>
            {
                var bucket = GetString(args, "bucket");
                var result = await _admin.KvListKeysAsync(bucket, ct).ConfigureAwait(false);
                return ToResult(result);
            });

        // ── Continuous Queries ─────────────────────────────────────────
        Register("list_continuous_queries", "List all active continuous queries (streams and materialized views)",
            Schema(),
            async (_, ct) =>
            {
                var result = await _admin.ListContinuousQueriesAsync(ct).ConfigureAwait(false);
                return ToResult(result);
            });
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Registration helpers
    // ═══════════════════════════════════════════════════════════════════

    private delegate Task<McpToolCallResult> ToolHandler(
        Dictionary<string, JsonElement> args, CancellationToken ct);

    private sealed record McpToolEntry(McpTool Schema, ToolHandler Handler, McpToolScope RequiredScope = McpToolScope.Read);

    // Overload without explicit scope — defaults to Read
    private void Register(string name, string description, McpJsonSchema inputSchema, ToolHandler handler)
        => Register(name, description, inputSchema, handler, McpToolScope.Read);

    private void Register(string name, string description, McpJsonSchema inputSchema, ToolHandler handler, McpToolScope scope)
    {
        var tool = new McpTool { Name = name, Description = description, InputSchema = inputSchema };
        _tools[name] = new McpToolEntry(tool, handler, scope);
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Schema builder helpers
    // ═══════════════════════════════════════════════════════════════════

    private static McpJsonSchema Schema(params (string Name, McpPropertySchema Prop, bool Required)[] props)
    {
        var schema = new McpJsonSchema();
        var required = new List<string>();
        foreach (var (name, prop, req) in props)
        {
            schema.Properties[name] = prop;
            if (req) required.Add(name);
        }
        if (required.Count > 0) schema.Required = required;
        return schema;
    }

    private static (string, McpPropertySchema, bool) Prop(
        string name, string type, string description, bool required = false)
        => (name, new McpPropertySchema { Type = type, Description = description }, required);

    // ═══════════════════════════════════════════════════════════════════
    //  Argument extraction helpers
    // ═══════════════════════════════════════════════════════════════════

    private static string GetString(Dictionary<string, JsonElement> args, string key)
    {
        if (args.TryGetValue(key, out var el))
            return el.ValueKind == JsonValueKind.String ? el.GetString()! : el.GetRawText();
        throw new ArgumentException($"Required parameter '{key}' is missing.");
    }

    private static string? GetStringOpt(Dictionary<string, JsonElement> args, string key)
    {
        if (args.TryGetValue(key, out var el) && el.ValueKind == JsonValueKind.String)
            return el.GetString();
        return null;
    }

    private static int? GetIntOpt(Dictionary<string, JsonElement> args, string key)
    {
        if (args.TryGetValue(key, out var el) && el.ValueKind == JsonValueKind.Number)
            return el.GetInt32();
        return null;
    }

    private static long? GetLongOpt(Dictionary<string, JsonElement> args, string key)
    {
        if (args.TryGetValue(key, out var el) && el.ValueKind == JsonValueKind.Number)
            return el.GetInt64();
        return null;
    }

    private static bool? GetBoolOpt(Dictionary<string, JsonElement> args, string key)
    {
        if (args.TryGetValue(key, out var el) &&
            (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False))
            return el.GetBoolean();
        return null;
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Result conversion helpers
    // ═══════════════════════════════════════════════════════════════════

    private static McpToolCallResult ToResult<T>(OperationResult<T> op)
    {
        if (op.IsSuccess)
        {
            var json = JsonSerializer.Serialize(op.Value, s_json);
            return new McpToolCallResult
            {
                Content = new List<McpContent> { McpContent.JsonContent(json) },
                IsError = false
            };
        }

        return ErrorResult(op.ErrorMessage ?? "Operation failed.");
    }

    private static McpToolCallResult ErrorResult(string message)
        => new()
        {
            Content = new List<McpContent> { McpContent.TextContent(message) },
            IsError = true
        };
}
