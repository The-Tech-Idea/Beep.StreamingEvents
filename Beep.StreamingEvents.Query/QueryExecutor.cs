// ───────────────────────────────────────────────────────────────
//  Query Executor — runs BeepQL statements against the streaming
//  engine by translating queries into FunctionConfig deployments
//  or point-in-time view snapshots.
// ───────────────────────────────────────────────────────────────

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Dynamic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Functions;
using TheTechIdea.Beep.StreamandEvents.QuerySyntax;
using FunctionWindowType = TheTechIdea.Beep.StreamandEvents.WindowType;
using SyntaxAggregateExpression = TheTechIdea.Beep.StreamandEvents.QuerySyntax.AggregateExpression;
using SyntaxBinaryExpression = TheTechIdea.Beep.StreamandEvents.QuerySyntax.BinaryExpression;
using SyntaxColumnRefExpression = TheTechIdea.Beep.StreamandEvents.QuerySyntax.ColumnRefExpression;
using SyntaxCreateMaterializedViewStatement = TheTechIdea.Beep.StreamandEvents.QuerySyntax.CreateMaterializedViewStatement;
using SyntaxCreateStreamStatement = TheTechIdea.Beep.StreamandEvents.QuerySyntax.CreateStreamStatement;
using SyntaxDropStatement = TheTechIdea.Beep.StreamandEvents.QuerySyntax.DropStatement;
using SyntaxExplainStatement = TheTechIdea.Beep.StreamandEvents.QuerySyntax.ExplainStatement;
using SyntaxExpression = TheTechIdea.Beep.StreamandEvents.QuerySyntax.Expression;
using SyntaxLiteralExpression = TheTechIdea.Beep.StreamandEvents.QuerySyntax.LiteralExpression;
using SyntaxParseException = TheTechIdea.Beep.StreamandEvents.QuerySyntax.BeepQLParseException;
using SyntaxParser = TheTechIdea.Beep.StreamandEvents.QuerySyntax.BeepQLParser;
using SyntaxSelectStatement = TheTechIdea.Beep.StreamandEvents.QuerySyntax.SelectStatement;
using SyntaxStatement = TheTechIdea.Beep.StreamandEvents.QuerySyntax.BeepQLStatement;
using SyntaxUnaryExpression = TheTechIdea.Beep.StreamandEvents.QuerySyntax.UnaryExpression;
using SyntaxWildcardExpression = TheTechIdea.Beep.StreamandEvents.QuerySyntax.WildcardExpression;
using SyntaxWindowKind = TheTechIdea.Beep.StreamandEvents.QuerySyntax.WindowKind;

namespace TheTechIdea.Beep.StreamandEvents.BeepQL;

/// <summary>
/// Central query engine that parses, plans, and executes BeepQL statements.
/// <list type="bullet">
/// <item>Pull queries → read from a registered materialized view snapshot.</item>
/// <item>Push queries → subscribe to a topic and stream rows through filters/projections.</item>
/// <item>CREATE STREAM / MATERIALIZED VIEW → deploy as managed functions.</item>
/// </list>
/// <para><b>Known limitations (Phase 06 gaps):</b></para>
/// <list type="bullet">
/// <item><b>P6-02 G-1:</b> Expression / AggregateExpression / KeyExpression strings are stored
/// in <c>FunctionConfig</c> but no built-in function evaluates them.  A <c>BeepQLExpressionCompiler</c>
/// is needed to compile these strings into delegates and call <c>Configure()</c>.</item>
/// <item><b>P6-02 G-2:</b> <c>CREATE STREAM</c>/<c>CREATE MATERIALIZED VIEW</c> call
/// <c>FunctionManager.DeployAsync</c> but do <b>not</b> follow up with <c>StartAsync</c> — the
/// function is deployed but never consuming.</item>
/// <item><b>P6-02 G-3:</b> For join functions the right-side topic (<c>JoinConfig.RightTopic</c>)
/// is configured but <c>FunctionManager</c> never polls it; <c>StreamJoinFunction._rightBuffer</c>
/// remains empty.</item>
/// <item><b>P6-02 G-4:</b> Push queries (<c>EMIT CHANGES</c>) create a fresh consumer group
/// and replay from offset 0 rather than starting at the topic tail.</item>
/// <item><b>P6-02 G-9:</b> <c>ContinuousQueryStatus</c> is set at deploy time only; it is
/// never refreshed from <c>FunctionManager.GetStatus</c>.  A crashed function stays
/// <c>Running</c> in the query layer.</item>
/// </list>
/// </summary>
public sealed class QueryExecutor : IQueryExecutor
{
    private readonly QueryPlanner _planner = new();
    private readonly FunctionManager? _functionManager;
    private readonly IStreamStorageProvider? _storageProvider;

    /// <summary>Registered materialized views that can be queried with pull queries.</summary>
    private readonly ConcurrentDictionary<string, IMaterializedViewAdapter> _views = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Active continuous queries (CREATE STREAM / CREATE MATERIALIZED VIEW).</summary>
    private readonly ConcurrentDictionary<string, ContinuousQueryInfo> _continuousQueries = new(StringComparer.OrdinalIgnoreCase);

    public QueryExecutor(FunctionManager? functionManager = null, IStreamStorageProvider? storageProvider = null)
    {
        _functionManager  = functionManager;
        _storageProvider  = storageProvider;
    }

    // ─── View registration ──────────────────────────────────────────────

    /// <summary>Register a materialized view by name so it can be queried.</summary>
    public void RegisterView(string name, IMaterializedViewAdapter view)
        => _views[name] = view ?? throw new ArgumentNullException(nameof(view));

    /// <summary>Unregister a materialized view.</summary>
    public bool UnregisterView(string name) => _views.TryRemove(name, out _);

    // ─── Execute (string) ───────────────────────────────────────────────

    /// <summary>Parse and execute a BeepQL string.</summary>
    public Task<QueryResult> ExecuteAsync(string ql, CancellationToken ct = default)
    {
        SyntaxStatement stmt;
        try
        {
            stmt = SyntaxParser.Parse(ql);
        }
        catch (SyntaxParseException ex)
        {
            return Task.FromResult(new QueryResult { ErrorMessage = ex.Message });
        }
        return ExecuteStatementAsync(stmt, ql, ct);
    }

    /// <summary>Return the execution plan without running the query.</summary>
    public ExecutionPlan Explain(string ql)
    {
        var stmt = SyntaxParser.Parse(ql);
        if (stmt is SyntaxExplainStatement ex)
            return _planner.Plan(ex.Query);
        if (stmt is SyntaxSelectStatement sel)
            return _planner.Plan(sel);
        return new ExecutionPlan();
    }

    // ─── Execute (statement) ────────────────────────────────────────────

    private async Task<QueryResult> ExecuteStatementAsync(SyntaxStatement stmt, string qlText, CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();

        // Dependency guards — return structured errors instead of NullReferenceException
        if (stmt is SyntaxCreateStreamStatement or SyntaxCreateMaterializedViewStatement && _functionManager is null)
            return new QueryResult
            {
                ErrorMessage = "QueryExecutor requires a FunctionManager to execute CREATE STREAM / CREATE MATERIALIZED VIEW statements.",
                ErrorCode = "QE-001"
            };

        if (stmt is SyntaxSelectStatement selGuard && selGuard.EmitChanges && _storageProvider is null)
            return new QueryResult
            {
                ErrorMessage = "QueryExecutor requires a StorageProvider for push queries.",
                ErrorCode = "QE-002"
            };

        try
        {
            QueryResult result = stmt switch
            {
                SyntaxSelectStatement sel => await ExecuteSelectAsync(sel, ct).ConfigureAwait(false),
                SyntaxCreateStreamStatement cs => await ExecuteCreateStreamAsync(cs, qlText, ct).ConfigureAwait(false),
                SyntaxCreateMaterializedViewStatement cmv => await ExecuteCreateViewAsync(cmv, qlText, ct).ConfigureAwait(false),
                SyntaxDropStatement drop => await ExecuteDropAsync(drop, ct).ConfigureAwait(false),
                SyntaxExplainStatement explain => ExecuteExplain(explain),
                _ => new QueryResult { ErrorMessage = $"Unsupported statement type: {stmt.GetType().Name}" }
            };
            result.ElapsedMs = sw.ElapsedMilliseconds;
            return result;
        }
        catch (Exception ex)
        {
            return new QueryResult { ErrorMessage = ex.Message, ElapsedMs = sw.ElapsedMilliseconds };
        }
    }

    // ─── SELECT ─────────────────────────────────────────────────────────

    private async Task<QueryResult> ExecuteSelectAsync(SyntaxSelectStatement sel, CancellationToken ct)
    {
        string source = sel.From.Source;

        // Push query → requires storage provider to subscribe
        if (sel.EmitChanges)
        {
            return new QueryResult
            {
                Mode = QueryMode.Push,
                ErrorMessage = _storageProvider is null
                    ? "Push queries require a storage provider. Use ExecutePushQueryAsync instead."
                    : null
            };
        }

        // Pull query → read from materialized view
        if (!_views.TryGetValue(source, out var view))
        {
            return new QueryResult
            {
                ErrorMessage = $"Unknown source '{source}'. Register a materialized view or use EMIT CHANGES for push queries."
            };
        }

        var allRows = new List<QueryRow>();
        await foreach (var kvp in view.GetAllAsync(ct).ConfigureAwait(false))
        {
            var row = FlattenToRow(kvp.Key, kvp.Value);

            if (sel.Where is not null && !EvaluateFilter(row, sel.Where))
                continue;

            var projected = ProjectRow(row, sel);
            allRows.Add(projected);
        }

        var columnNames = allRows.Count > 0
            ? new List<string>(allRows[0].Values.Keys)
            : sel.Columns.Select(c => c.Alias ?? c.Expression.ToString() ?? "?").ToList();

        return new QueryResult
        {
            Mode        = QueryMode.Pull,
            ColumnNames = columnNames,
            Rows        = allRows
        };
    }

    /// <summary>
    /// Execute a push query — returns an <see cref="IAsyncEnumerable{QueryRow}"/>
    /// that yields rows as they arrive on the source topic.
    /// </summary>
    public async IAsyncEnumerable<QueryRow> ExecutePushQueryAsync(
        string ql,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var stmt = SyntaxParser.Parse(ql);
        if (stmt is not SyntaxSelectStatement sel || !sel.EmitChanges)
            throw new InvalidOperationException("Only SELECT ... EMIT CHANGES is supported for push queries.");

        if (_storageProvider is null)
            throw new InvalidOperationException("Push queries require a storage provider.");

        string topic = sel.From.Source;

        await foreach (var msg in _storageProvider.ReadAsync(topic, "__beepql_push_" + Guid.NewGuid().ToString("N")[..8], ct).ConfigureAwait(false))
        {
            QueryRow row;
            try
            {
                var dict = JsonSerializer.Deserialize<Dictionary<string, object?>>(msg.PayloadBytes.Span) 
                           ?? new Dictionary<string, object?>();
                row = new QueryRow();
                foreach (var kvp in dict)
                    row.Values[kvp.Key] = UnwrapJsonElement(kvp.Value);
            }
            catch
            {
                continue; // skip unparseable messages
            }

            if (sel.Where is not null && !EvaluateFilter(row, sel.Where))
                continue;

            yield return ProjectRow(row, sel);
        }
    }

    // ─── CREATE STREAM ──────────────────────────────────────────────────

    private async Task<QueryResult> ExecuteCreateStreamAsync(SyntaxCreateStreamStatement cs, string qlText, CancellationToken ct)
    {
        if (_functionManager is null)
            return new QueryResult { ErrorMessage = "CREATE STREAM requires FunctionManager to be configured." };

        string outputTopic = cs.StreamName;
        var sel = cs.Query;

        var config = new FunctionConfig
        {
            Name        = $"beepql_stream_{cs.StreamName}",
            InputTopic  = sel.From.Source,
            OutputTopic = outputTopic,
            Type        = sel.Where is not null ? FunctionType.Filter : FunctionType.Map,
            Expression  = sel.Where?.ToString()
        };

        if (sel.Join is not null)
        {
            config.Type = FunctionType.Join;
            config.Join = new JoinConfig
            {
                RightTopic = sel.Join.Source,
                Window     = sel.Join.Within ?? TimeSpan.FromMinutes(5)
            };
        }

        var result = await _functionManager.DeployAsync(config, ct).ConfigureAwait(false);

        var info = new ContinuousQueryInfo
        {
            QueryId     = config.Name,
            Name        = cs.StreamName,
            QueryText   = qlText,
            Kind        = ContinuousQueryKind.Stream,
            OutputTopic = outputTopic,
            CreatedAt   = DateTimeOffset.UtcNow,
            Status      = result.Success ? ContinuousQueryStatus.Running : ContinuousQueryStatus.Failed
        };
        _continuousQueries[cs.StreamName] = info;

        return result.Success
            ? new QueryResult
              {
                  ColumnNames = new List<string> { "Result" },
                  Rows = new List<QueryRow> { SingleValueRow("Result", $"Stream '{cs.StreamName}' created → topic '{outputTopic}'") }
              }
            : new QueryResult { ErrorMessage = result.Message };
    }

    // ─── CREATE MATERIALIZED VIEW ───────────────────────────────────────

    private async Task<QueryResult> ExecuteCreateViewAsync(SyntaxCreateMaterializedViewStatement cmv, string qlText, CancellationToken ct)
    {
        if (_functionManager is null)
            return new QueryResult { ErrorMessage = "CREATE MATERIALIZED VIEW requires FunctionManager to be configured." };

        var sel = cmv.Query;
        bool hasAgg = sel.Columns.Any(c => ContainsAggregate(c.Expression));

        var config = new FunctionConfig
        {
            Name        = $"beepql_view_{cmv.ViewName}",
            InputTopic  = sel.From.Source,
            OutputTopic = $"__mv_{cmv.ViewName}",
            Type        = hasAgg ? FunctionType.Aggregate : FunctionType.Map,
            Expression  = sel.Where?.ToString()
        };

        if (sel.GroupBy.Count > 0)
            config.KeyExpression = string.Join(", ", sel.GroupBy.Select(e => e.ToString()));

        if (hasAgg)
        {
            var aggExprs = new List<string>();
            foreach (var c in sel.Columns)
                CollectAggregateStrings(c.Expression, aggExprs);
            config.AggregateExpression = string.Join("; ", aggExprs);
        }

        if (sel.Window is not null)
        {
            config.Type = FunctionType.Window;
            config.Window = new WindowConfig
            {
                Type = sel.Window.Kind switch
                {
                    SyntaxWindowKind.Tumbling => FunctionWindowType.Tumbling,
                    SyntaxWindowKind.Hopping  => FunctionWindowType.Hopping,
                    SyntaxWindowKind.Session  => FunctionWindowType.Session,
                    SyntaxWindowKind.Sliding  => throw new NotSupportedException(
                        "SLIDING windows are not yet implemented. Use HOPPING with a slide interval instead."),
                    _                   => FunctionWindowType.Tumbling
                },
                Size  = sel.Window.Size,
                Slide = sel.Window.Advance,
                Gap   = sel.Window.Gap
            };
        }

        var result = await _functionManager.DeployAsync(config, ct).ConfigureAwait(false);

        var info = new ContinuousQueryInfo
        {
            QueryId     = config.Name,
            Name        = cmv.ViewName,
            QueryText   = qlText,
            Kind        = ContinuousQueryKind.MaterializedView,
            OutputTopic = config.OutputTopic,
            CreatedAt   = DateTimeOffset.UtcNow,
            Status      = result.Success ? ContinuousQueryStatus.Running : ContinuousQueryStatus.Failed
        };
        _continuousQueries[cmv.ViewName] = info;

        return result.Success
            ? new QueryResult
              {
                  ColumnNames = new List<string> { "Result" },
                  Rows = new List<QueryRow> { SingleValueRow("Result", $"Materialized view '{cmv.ViewName}' created.") }
              }
            : new QueryResult { ErrorMessage = result.Message };
    }

    // ─── DROP ───────────────────────────────────────────────────────────

    private async Task<QueryResult> ExecuteDropAsync(SyntaxDropStatement drop, CancellationToken ct)
    {
        if (!_continuousQueries.TryRemove(drop.Name, out var info))
            return new QueryResult { ErrorMessage = $"'{drop.Name}' not found." };

        if (_functionManager is not null)
        {
            try { await _functionManager.DeleteAsync(info.QueryId, ct).ConfigureAwait(false); }
            catch { /* best effort */ }
        }

        if (drop.TargetKind == DropTargetKind.MaterializedView)
            UnregisterView(drop.Name);

        return new QueryResult
        {
            ColumnNames = new List<string> { "Result" },
            Rows = new List<QueryRow> { SingleValueRow("Result", $"{drop.TargetKind} '{drop.Name}' dropped.") }
        };
    }

    // ─── EXPLAIN ────────────────────────────────────────────────────────

    private QueryResult ExecuteExplain(SyntaxExplainStatement explain)
    {
        var plan = _planner.Plan(explain.Query);
        var rows = plan.Nodes.Select((n, i) =>
        {
            var r = new QueryRow();
            r["Step"]        = i + 1;
            r["Operation"]   = n.Kind.ToString();
            r["Description"] = n.Description;
            r["EstCost"]     = n.EstCost;
            return r;
        }).ToList();

        return new QueryResult
        {
            ColumnNames = new List<string> { "Step", "Operation", "Description", "EstCost" },
            Rows        = rows,
            Mode        = QueryMode.Pull
        };
    }

    // ─── Continuous query management ────────────────────────────────────

    public IReadOnlyList<ContinuousQueryInfo> ListContinuousQueries()
        => _continuousQueries.Values.ToList();

    public ContinuousQueryInfo? GetContinuousQuery(string name)
        => _continuousQueries.TryGetValue(name, out var q) ? q : null;

    // ─── Filter evaluation (expression interpreter) ─────────────────────

    internal static bool EvaluateFilter(QueryRow row, SyntaxExpression expr)
    {
        var result = EvaluateExpression(row, expr);
        return result is true or (> 0.0);
    }

    internal static object? EvaluateExpression(QueryRow row, SyntaxExpression expr)
    {
        switch (expr)
        {
            case SyntaxLiteralExpression lit:
                return lit.Value;

            case SyntaxColumnRefExpression col:
                return row[col.ColumnName];

            case SyntaxWildcardExpression:
                return true;

            case SyntaxUnaryExpression un:
                var operand = EvaluateExpression(row, un.Operand);
                return un.Operator switch
                {
                    UnaryOp.Not    => operand is bool b ? !b : (object?)null,
                    UnaryOp.Negate => operand is double d ? -d : null,
                    _ => null
                };

            case SyntaxBinaryExpression bin:
                var l = EvaluateExpression(row, bin.Left);
                var r = EvaluateExpression(row, bin.Right);
                return EvaluateBinaryOp(bin.Operator, l, r);

            default:
                return null;
        }
    }

    private static object? EvaluateBinaryOp(BinaryOp op, object? l, object? r)
    {
        // Logical
        if (op == BinaryOp.And) return ToBool(l) && ToBool(r);
        if (op == BinaryOp.Or)  return ToBool(l) || ToBool(r);

        // Comparison (coerce to double if possible)
        double? ld = ToDouble(l), rd = ToDouble(r);
        if (ld.HasValue && rd.HasValue)
        {
            return op switch
            {
                BinaryOp.Eq  => ld.Value == rd.Value,
                BinaryOp.Neq => ld.Value != rd.Value,
                BinaryOp.Lt  => ld.Value <  rd.Value,
                BinaryOp.Lte => ld.Value <= rd.Value,
                BinaryOp.Gt  => ld.Value >  rd.Value,
                BinaryOp.Gte => ld.Value >= rd.Value,
                BinaryOp.Add => ld.Value +  rd.Value,
                BinaryOp.Sub => ld.Value -  rd.Value,
                BinaryOp.Mul => ld.Value *  rd.Value,
                BinaryOp.Div => rd.Value != 0 ? ld.Value / rd.Value : (object?)null,
                BinaryOp.Mod => rd.Value != 0 ? ld.Value % rd.Value : null,
                _ => null
            };
        }

        // String comparison
        string? ls = l?.ToString(), rs = r?.ToString();
        return op switch
        {
            BinaryOp.Eq   => string.Equals(ls, rs, StringComparison.OrdinalIgnoreCase),
            BinaryOp.Neq  => !string.Equals(ls, rs, StringComparison.OrdinalIgnoreCase),
            BinaryOp.Like => ls is not null && rs is not null && MatchLike(ls, rs),
            _ => (object?)null
        };
    }

    // ─── Row helpers ────────────────────────────────────────────────────

    private static QueryRow FlattenToRow(object key, object value)
    {
        var row = new QueryRow();
        row["_key"] = key;

        if (value is IDictionary<string, object?> dict)
        {
            foreach (var kvp in dict)
                row.Values[kvp.Key] = kvp.Value;
        }
        else if (value is JsonElement je)
        {
            FlattenJsonElement(row, je);
        }
        else
        {
            row["_value"] = value;
        }
        return row;
    }

    private static void FlattenJsonElement(QueryRow row, JsonElement je)
    {
        if (je.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in je.EnumerateObject())
                row.Values[prop.Name] = UnwrapJsonElement(prop.Value);
        }
        else
        {
            row["_value"] = UnwrapJsonElement(je);
        }
    }

    private static object? UnwrapJsonElement(object? val) => val switch
    {
        JsonElement el => el.ValueKind switch
        {
            JsonValueKind.String  => el.GetString(),
            JsonValueKind.Number  => el.TryGetInt64(out long ln) ? (object)ln : el.GetDouble(),
            JsonValueKind.True    => true,
            JsonValueKind.False   => false,
            JsonValueKind.Null    => null,
            _ => el.GetRawText()
        },
        _ => val
    };

    private static QueryRow ProjectRow(QueryRow source, SyntaxSelectStatement sel)
    {
        // SELECT *
        if (sel.Columns.Count == 1 && sel.Columns[0].Expression is SyntaxWildcardExpression w && w.TableAlias is null)
            return source;

        var projected = new QueryRow();
        foreach (var col in sel.Columns)
        {
            string name = col.Alias ?? col.Expression.ToString() ?? "?";
            if (col.Expression is SyntaxWildcardExpression)
            {
                foreach (var kvp in source.Values)
                    projected.Values[kvp.Key] = kvp.Value;
            }
            else if (col.Expression is SyntaxColumnRefExpression cref)
            {
                projected[name] = source[cref.ColumnName];
            }
            else
            {
                projected[name] = EvaluateExpression(source, col.Expression);
            }
        }
        return projected;
    }

    private static QueryRow SingleValueRow(string col, object? value)
    {
        var row = new QueryRow();
        row[col] = value;
        return row;
    }

    // ─── Utility ────────────────────────────────────────────────────────

    private static bool ToBool(object? v) => v switch
    {
        bool b   => b,
        double d => d != 0.0,
        string s => s.Length > 0,
        null     => false,
        _        => true
    };

    private static double? ToDouble(object? v) => v switch
    {
        double d  => d,
        int i     => i,
        long l    => l,
        float f   => f,
        decimal m => (double)m,
        string s when double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) => d,
        _ => null
    };

    private static bool MatchLike(string value, string pattern)
    {
        // Simple LIKE: % = any chars, _ = single char
        string regex = "^" + System.Text.RegularExpressions.Regex.Escape(pattern)
            .Replace("%", ".*").Replace("_", ".") + "$";
        return System.Text.RegularExpressions.Regex.IsMatch(value, regex, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    private static bool ContainsAggregate(SyntaxExpression expr) => expr switch
    {
        SyntaxAggregateExpression => true,
        SyntaxBinaryExpression b  => ContainsAggregate(b.Left) || ContainsAggregate(b.Right),
        SyntaxUnaryExpression u   => ContainsAggregate(u.Operand),
        _ => false
    };

    private static void CollectAggregateStrings(SyntaxExpression expr, List<string> result)
    {
        switch (expr)
        {
            case SyntaxAggregateExpression a: result.Add(a.ToString()); break;
            case SyntaxBinaryExpression b:
                CollectAggregateStrings(b.Left, result);
                CollectAggregateStrings(b.Right, result);
                break;
            case SyntaxUnaryExpression u:
                CollectAggregateStrings(u.Operand, result);
                break;
        }
    }

    public async ValueTask DisposeAsync()
    {
        // Continuous query cleanup is done through FunctionManager
        _continuousQueries.Clear();
        _views.Clear();
    }
}

// ─── Query-local storage abstraction (simplified read-only view) ────────

/// <summary>
/// Adapter for reading from a topic via <see cref="IStreamStorageProvider"/>.
/// </summary>
public interface IStreamStorageProvider
{
    IAsyncEnumerable<StreamMessage> ReadAsync(string topic, string consumerGroup, CancellationToken ct);
}

public sealed class StreamMessage
{
    public ReadOnlyMemory<byte> PayloadBytes { get; set; }
    public IReadOnlyDictionary<string, string>? Headers { get; set; }
}
