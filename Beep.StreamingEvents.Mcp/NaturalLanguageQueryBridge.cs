// ───────────────────────────────────────────────────────────────────────
//  Beep.StreamingEvents — Phase 11 · Natural Language Query Bridge
//  Provides context to AI agents so they can convert natural language
//  questions to BeepQL, then executes the generated query.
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

namespace TheTechIdea.Beep.StreamandEvents.Mcp;

/// <summary>
/// Bridges natural language questions to the BeepQL query engine.
/// <para>
/// AI agents call <see cref="BuildQueryContextAsync"/> to get topic/schema metadata,
/// then send the context + question to the LLM for BeepQL generation.
/// The agent can subsequently execute the result via <c>query_stream</c>.
/// </para>
/// </summary>
public sealed class NaturalLanguageQueryBridge
{
    private readonly IStreamingAdminService _admin;

    private static readonly JsonSerializerOptions s_json = new()
    {
        PropertyNamingPolicy   = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        WriteIndented          = true
    };

    public NaturalLanguageQueryBridge(IStreamingAdminService admin)
    {
        ArgumentNullException.ThrowIfNull(admin);
        _admin = admin;
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Build NL → BeepQL Context
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// Assembles context about available topics, schemas and sample data
    /// that an AI agent can use to translate natural language into BeepQL.
    /// </summary>
    public async Task<NlQueryContext> BuildQueryContextAsync(
        string question,
        string? additionalContext = null,
        CancellationToken ct = default)
    {
        var ctx = new NlQueryContext { Question = question };

        // Gather available topics
        var topicsResult = await _admin.GetTopicsAsync(
            new PaginationRequest { Page = 1, PageSize = 200 }, null, ct).ConfigureAwait(false);
        if (topicsResult.IsSuccess && topicsResult.Value is not null)
        {
            ctx.AvailableTopics = topicsResult.Value.Items
                .Select(t => new NlTopicInfo
                {
                    Name           = t.Name,
                    PartitionCount = t.PartitionCount,
                    MessageCount   = t.MessageCount,
                    IsInternal     = t.IsInternal
                })
                .ToList();
        }

        // Gather schemas
        var schemasResult = await _admin.GetSchemasAsync(
            new PaginationRequest { Page = 1, PageSize = 200 }, ct).ConfigureAwait(false);
        if (schemasResult.IsSuccess && schemasResult.Value is not null)
        {
            ctx.AvailableSchemas = schemasResult.Value.Items
                .Select(s => new NlSchemaInfo
                {
                    Subject = s.Subject,
                    Format  = s.Format,
                    Content = s.Content
                })
                .ToList();
        }

        // Gather continuous queries for reference
        var queriesResult = await _admin.ListContinuousQueriesAsync(ct).ConfigureAwait(false);
        if (queriesResult.IsSuccess && queriesResult.Value is not null)
        {
            ctx.ActiveContinuousQueries = queriesResult.Value
                .Select(q => new NlContinuousQueryInfo { Name = q.Name, QueryText = q.QueryText, Kind = q.Kind })
                .ToList();
        }

        // Build the system prompt with BeepQL reference
        ctx.SystemPrompt = BuildSystemPrompt(ctx, additionalContext);

        return ctx;
    }

    /// <summary>
    /// Convenience method: builds context, provides BeepQL reference, and if the agent
    /// can infer the query, attempts to execute it automatically.
    /// Returns a <see cref="NlQueryResult"/> with the context, suggested query, and
    /// optionally the execution result.
    /// </summary>
    public async Task<NlQueryResult> ProcessQuestionAsync(
        string question,
        string? additionalContext = null,
        CancellationToken ct = default)
    {
        var ctx = await BuildQueryContextAsync(question, additionalContext, ct).ConfigureAwait(false);

        // Attempt simple pattern matching for common questions
        var suggestedQl = TryInferBeepQL(question, ctx);

        var nlResult = new NlQueryResult
        {
            Context      = ctx,
            SuggestedQl  = suggestedQl,
            CanAutoRun   = suggestedQl is not null
        };

        if (suggestedQl is not null)
        {
            var execResult = await _admin.ExecuteQueryAsync(suggestedQl, ct).ConfigureAwait(false);
            if (execResult.IsSuccess)
            {
                nlResult.ExecutionResult = execResult.Value;
            }
            else
            {
                nlResult.ExecutionError = execResult.ErrorMessage;
                nlResult.CanAutoRun = false;
            }
        }

        return nlResult;
    }

    // ═══════════════════════════════════════════════════════════════════
    //  System Prompt Builder
    // ═══════════════════════════════════════════════════════════════════

    private static string BuildSystemPrompt(NlQueryContext ctx, string? additionalContext)
    {
        var sb = new StringBuilder();

        sb.AppendLine("You are a BeepQL query assistant. BeepQL is a SQL-like language for querying streaming data.");
        sb.AppendLine();
        sb.AppendLine("## BeepQL Syntax Reference");
        sb.AppendLine();
        sb.AppendLine("### Pull queries (read from materialized views):");
        sb.AppendLine("```sql");
        sb.AppendLine("SELECT col1, col2 FROM view_name WHERE condition;");
        sb.AppendLine("SELECT COUNT(*), AVG(value) FROM view_name GROUP BY key;");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("### Push queries (subscribe to live stream, continuous output):");
        sb.AppendLine("```sql");
        sb.AppendLine("SELECT * FROM topic_name EMIT CHANGES;");
        sb.AppendLine("SELECT key, value FROM topic_name WHERE key = 'x' EMIT CHANGES;");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("### Create persistent streams:");
        sb.AppendLine("```sql");
        sb.AppendLine("CREATE STREAM stream_name AS SELECT col1, col2 FROM source WHERE condition;");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("### Create materialized views:");
        sb.AppendLine("```sql");
        sb.AppendLine("CREATE MATERIALIZED VIEW view_name AS SELECT key, COUNT(*) FROM source GROUP BY key;");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("### Window functions:");
        sb.AppendLine("```sql");
        sb.AppendLine("SELECT key, SUM(value) FROM source WINDOW TUMBLING (SIZE 1 HOUR) GROUP BY key EMIT CHANGES;");
        sb.AppendLine("SELECT key, AVG(value) FROM source WINDOW HOPPING (SIZE 1 HOUR, ADVANCE 10 MINUTE) GROUP BY key;");
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("### Aggregates: COUNT, SUM, AVG, MIN, MAX, DISTINCT_COUNT");
        sb.AppendLine("### Operators: =, !=, <, <=, >, >=, AND, OR, NOT, LIKE");
        sb.AppendLine();

        if (ctx.AvailableTopics is { Count: > 0 })
        {
            sb.AppendLine("## Available Topics");
            foreach (var t in ctx.AvailableTopics.Where(t => !t.IsInternal))
                sb.AppendLine($"- **{t.Name}** ({t.PartitionCount} partitions, {t.MessageCount:N0} messages)");
            sb.AppendLine();
        }

        if (ctx.AvailableSchemas is { Count: > 0 })
        {
            sb.AppendLine("## Available Schemas");
            foreach (var s in ctx.AvailableSchemas.Take(10))
            {
                sb.AppendLine($"- **{s.Subject}** ({s.Format})");
                if (!string.IsNullOrWhiteSpace(s.Content))
                    sb.AppendLine($"  ```{s.Content.Substring(0, Math.Min(s.Content.Length, 200))}```");
            }
            sb.AppendLine();
        }

        if (ctx.ActiveContinuousQueries is { Count: > 0 })
        {
            sb.AppendLine("## Active Continuous Queries");
            foreach (var q in ctx.ActiveContinuousQueries)
                sb.AppendLine($"- **{q.Name}** ({q.Kind}): `{q.QueryText}`");
            sb.AppendLine();
        }

        if (!string.IsNullOrWhiteSpace(additionalContext))
        {
            sb.AppendLine("## Additional Context");
            sb.AppendLine(additionalContext);
            sb.AppendLine();
        }

        sb.AppendLine("## Instructions");
        sb.AppendLine("Generate a single BeepQL query that answers the user's question. Return ONLY the query, no explanation.");

        return sb.ToString();
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Simple Pattern Inference
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// Attempts simple heuristic matching for common patterns. Returns null if
    /// the question is too complex for rule-based inference.
    /// </summary>
    private static string? TryInferBeepQL(string question, NlQueryContext ctx)
    {
        if (ctx.AvailableTopics is null || ctx.AvailableTopics.Count == 0)
            return null;

        var q    = question.Trim().ToLowerInvariant();
        var topic = FindMentionedTopic(q, ctx.AvailableTopics);

        if (topic is null) return null;

        // "show me all/latest messages from <topic>"
        if (q.Contains("all messages") || q.Contains("latest messages") || q.Contains("show me") || q.Contains("read from"))
            return $"SELECT * FROM {topic} EMIT CHANGES;";

        // "count messages in <topic>"
        if (q.Contains("count") || q.Contains("how many"))
            return $"SELECT COUNT(*) FROM {topic};";

        return null;
    }

    private static string? FindMentionedTopic(string question, IReadOnlyList<NlTopicInfo> topics)
    {
        foreach (var t in topics)
        {
            if (!t.IsInternal && question.Contains(t.Name.ToLowerInvariant()))
                return t.Name;
        }
        return null;
    }
}

// ════════════════════════════════════════════════════════════════════════
//  NL Query Models
// ════════════════════════════════════════════════════════════════════════

public sealed class NlQueryContext
{
    public string Question { get; set; } = "";
    public string? SystemPrompt { get; set; }
    public IReadOnlyList<NlTopicInfo>? AvailableTopics { get; set; }
    public IReadOnlyList<NlSchemaInfo>? AvailableSchemas { get; set; }
    public IReadOnlyList<NlContinuousQueryInfo>? ActiveContinuousQueries { get; set; }
}

public sealed class NlTopicInfo
{
    public string Name { get; set; } = "";
    public int PartitionCount { get; set; }
    public long MessageCount { get; set; }
    public bool IsInternal { get; set; }
}

public sealed class NlSchemaInfo
{
    public string Subject { get; set; } = "";
    public string? Format { get; set; }
    public string? Content { get; set; }
}

public sealed class NlContinuousQueryInfo
{
    public string Name { get; set; } = "";
    public string? QueryText { get; set; }
    public string? Kind { get; set; }
}

public sealed class NlQueryResult
{
    public NlQueryContext Context { get; set; } = new();
    public string? SuggestedQl { get; set; }
    public bool CanAutoRun { get; set; }
    public QueryResultDto? ExecutionResult { get; set; }
    public string? ExecutionError { get; set; }
}
