// ───────────────────────────────────────────────────────────────
//  Query runtime models — results, rows, and continuous queries
// ───────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;
using System.Threading;

namespace TheTechIdea.Beep.StreamandEvents.BeepQL;

// ─── Query execution modes ──────────────────────────────────────────────

public enum QueryMode
{
    /// <summary>One-shot point-in-time snapshot (e.g. query a materialized view).</summary>
    Pull,
    /// <summary>Continuous streaming results (EMIT CHANGES).</summary>
    Push
}

// ─── Query row — one result record ──────────────────────────────────────

public sealed class QueryRow
{
    /// <summary>Column values keyed by column name.</summary>
    public Dictionary<string, object?> Values { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public object? this[string column]
    {
        get => Values.TryGetValue(column, out var v) ? v : null;
        set => Values[column] = value;
    }
}

// ─── Query result — returned by pull queries ────────────────────────────

public sealed class QueryResult
{
    public List<string>   ColumnNames { get; set; } = new();
    public List<QueryRow> Rows        { get; set; } = new();
    public QueryMode      Mode        { get; set; } = QueryMode.Pull;
    public long           ElapsedMs   { get; set; }
    public string?        ErrorMessage { get; set; }
    public string?        ErrorCode    { get; set; }
    public bool           IsSuccess    => ErrorMessage is null;
}

// ─── Continuous query info ──────────────────────────────────────────────

public sealed class ContinuousQueryInfo
{
    public string           QueryId      { get; set; } = string.Empty;
    public string           Name         { get; set; } = string.Empty;
    public string           QueryText    { get; set; } = string.Empty;
    public ContinuousQueryKind Kind      { get; set; }
    public string?          OutputTopic  { get; set; }
    public DateTimeOffset   CreatedAt    { get; set; }
    public ContinuousQueryStatus Status  { get; set; }
}

public enum ContinuousQueryKind { Stream, MaterializedView }
public enum ContinuousQueryStatus { Running, Paused, Failed, Stopped }

// ─── Execution plan (explain) ───────────────────────────────────────────

public sealed class ExecutionPlan
{
    public List<PlanNode> Nodes { get; set; } = new();

    public override string ToString()
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < Nodes.Count; i++)
        {
            sb.Append(new string(' ', i * 2));
            sb.AppendLine(Nodes[i].ToString());
        }
        return sb.ToString();
    }
}

public sealed class PlanNode
{
    public PlanNodeKind Kind        { get; set; }
    public string       Description { get; set; } = string.Empty;
    /// <summary>Estimated cost weight (relative, higher = more expensive).</summary>
    public double       EstCost     { get; set; }

    public override string ToString() => $"[{Kind}] {Description} (cost: {EstCost:F1})";
}

public enum PlanNodeKind
{
    Scan, Filter, Project, Aggregate, Window, Join, Sink
}
