// ───────────────────────────────────────────────────────────────
//  BeepQL Query Executor — executes parsed queries against
//  materialized views and streams.
// ───────────────────────────────────────────────────────────────

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.BeepQL;

/// <summary>
/// Default implementation of <see cref="IQueryExecutor"/> that parses BeepQL queries
/// and executes them against registered materialized views.
/// </summary>
public sealed class BeepQLQueryExecutor : IQueryExecutor
{
    private readonly ConcurrentDictionary<string, IMaterializedViewAdapter> _views = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ContinuousQueryInfo> _continuousQueries = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _pushQueryCancellations = new(StringComparer.OrdinalIgnoreCase);
    private readonly IBrokerAdapter? _broker;
    private readonly IEventSerializer? _serializer;
    private volatile bool _disposed;

    public BeepQLQueryExecutor(IBrokerAdapter? broker = null, IEventSerializer? serializer = null)
    {
        _broker = broker;
        _serializer = serializer;
    }

    // ── IQueryExecutor ──────────────────────────────────────────────────

    public async Task<QueryResult> ExecuteAsync(string ql, CancellationToken ct = default)
    {
        ThrowIfDisposed();

        var sw = Stopwatch.StartNew();
        try
        {
            var parsed = BeepQLParser.Parse(ql);

            return parsed.Mode switch
            {
                QueryMode.Pull => await ExecutePullQueryAsync(parsed, ct).ConfigureAwait(false),
                QueryMode.Push => await ExecutePushQueryAsync(parsed, ct).ConfigureAwait(false),
                _ => throw new BeepQLParseException($"Unsupported query mode: {parsed.Mode}")
            };
        }
        catch (BeepQLParseException ex)
        {
            sw.Stop();
            return new QueryResult
            {
                Mode = QueryMode.Pull,
                ElapsedMs = sw.ElapsedMilliseconds,
                ErrorMessage = ex.Message,
                ErrorCode = "PARSE_ERROR"
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new QueryResult
            {
                Mode = QueryMode.Pull,
                ElapsedMs = sw.ElapsedMilliseconds,
                ErrorMessage = ex.Message,
                ErrorCode = "EXECUTION_ERROR"
            };
        }
        finally
        {
            sw.Stop();
        }
    }

    public ExecutionPlan Explain(string ql)
    {
        ThrowIfDisposed();
        var parsed = BeepQLParser.Parse(ql);
        return BuildExecutionPlan(parsed);
    }

    public IReadOnlyList<ContinuousQueryInfo> ListContinuousQueries()
    {
        ThrowIfDisposed();
        return _continuousQueries.Values.ToList();
    }

    public void RegisterView(string name, IMaterializedViewAdapter view)
    {
        ThrowIfDisposed();
        _views[name] = view ?? throw new ArgumentNullException(nameof(view));
    }

    public bool UnregisterView(string name)
    {
        ThrowIfDisposed();
        return _views.TryRemove(name, out _);
    }

    public ValueTask DisposeAsync()
    {
        _disposed = true;

        // Cancel all running push queries
        foreach (var cts in _pushQueryCancellations.Values)
        {
            try { cts.Cancel(); } catch { }
        }
        _pushQueryCancellations.Clear();
        _continuousQueries.Clear();

        return ValueTask.CompletedTask;
    }

    // ── Pull Query Execution ────────────────────────────────────────────

    private async Task<QueryResult> ExecutePullQueryAsync(ParsedQuery query, CancellationToken ct)
    {
        var result = new QueryResult { Mode = QueryMode.Pull };

        if (!_views.TryGetValue(query.Source, out var view))
        {
            result.ErrorMessage = $"View '{query.Source}' not found";
            result.ErrorCode = "VIEW_NOT_FOUND";
            return result;
        }

        var sw = Stopwatch.StartNew();

        // Get all rows from the view
        var rows = new List<QueryRow>();
        await foreach (var kvp in view.GetAllAsync(ct).ConfigureAwait(false))
        {
            var row = new QueryRow();
            row["key"] = kvp.Key;
            row["value"] = kvp.Value;

            // If value is a dictionary, flatten it into columns
            if (kvp.Value is System.Collections.IDictionary dict)
            {
                foreach (var key in dict.Keys)
                {
                    row[key.ToString()] = dict[key];
                }
            }

            rows.Add(row);
        }

        // Apply WHERE filter
        if (query.Where != null)
        {
            rows = rows.Where(r => EvaluateWhere(r, query.Where)).ToList();
        }

        // Apply GROUP BY + aggregates
        if (query.GroupBy != null)
        {
            rows = ApplyGroupBy(rows, query);
        }

        // Apply ORDER BY
        if (query.OrderBy != null)
        {
            var col = query.OrderBy.Column;
            rows = query.OrderBy.Ascending
                ? rows.OrderBy(r => r[col]?.ToString() ?? string.Empty, StringComparer.OrdinalIgnoreCase).ToList()
                : rows.OrderByDescending(r => r[col]?.ToString() ?? string.Empty, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Apply LIMIT
        if (query.Limit.HasValue)
        {
            rows = rows.Take(query.Limit.Value).ToList();
        }

        // Build column names
        if (query.IsSelectStar)
        {
            if (rows.Count > 0)
                result.ColumnNames.AddRange(rows[0].Values.Keys);
        }
        else
        {
            result.ColumnNames.AddRange(query.Columns.Select(c => c.Alias ?? c.Expression));
        }

        result.Rows = rows;
        sw.Stop();
        result.ElapsedMs = sw.ElapsedMilliseconds;

        return result;
    }

    // ── Push Query Execution ────────────────────────────────────────────

    private async Task<QueryResult> ExecutePushQueryAsync(ParsedQuery query, CancellationToken ct)
    {
        if (_broker == null || _serializer == null)
        {
            return new QueryResult
            {
                Mode = QueryMode.Push,
                ErrorMessage = "Push queries require a broker adapter and serializer",
                ErrorCode = "PUSH_NOT_SUPPORTED"
            };
        }

        var queryId = Guid.NewGuid().ToString("N");
        var info = new ContinuousQueryInfo
        {
            QueryId = queryId,
            Name = query.Source,
            QueryText = $"PUSH: {query.Source}",
            Kind = ContinuousQueryKind.Stream,
            OutputTopic = query.OutputTopic,
            CreatedAt = DateTimeOffset.UtcNow,
            Status = ContinuousQueryStatus.Running
        };

        _continuousQueries[queryId] = info;

        // Create a cancellable token for this push query (linked to caller's token)
        var queryCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _pushQueryCancellations[queryId] = queryCts;

        // Start background subscription to source topic
        _ = Task.Run(async () =>
        {
            try
            {
                var subscribeRequest = new BrokerSubscribeRequest
                {
                    Topic = query.Source,
                    AutoCommit = false,
                    ConsumerGroupId = $"beepql-push-{queryId}"
                };

                await foreach (var msg in _broker.SubscribeAsync(subscribeRequest, queryCts.Token).ConfigureAwait(false))
                {
                    if (queryCts.Token.IsCancellationRequested) break;

                    // Apply WHERE filter
                    var row = BuildRowFromMessage(msg);
                    if (query.Where != null && !EvaluateWhere(row, query.Where))
                        continue;

                    // If output topic specified, publish filtered result
                    if (!string.IsNullOrEmpty(query.OutputTopic))
                    {
                        await _broker.PublishAsync(new BrokerPublishRequest
                        {
                            Topic = query.OutputTopic,
                            EventId = msg.EventId,
                            PartitionKey = msg.EventId,
                            PayloadBytes = msg.PayloadBytes,
                            ContentType = msg.ContentType,
                            Headers = msg.Headers
                        }, queryCts.Token).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected on cancellation
            }
            finally
            {
                if (_continuousQueries.TryGetValue(queryId, out var qi))
                    qi.Status = ContinuousQueryStatus.Stopped;
                _pushQueryCancellations.TryRemove(queryId, out _);
                queryCts.Dispose();
            }
        }, queryCts.Token);

        return new QueryResult
        {
            Mode = QueryMode.Push,
            ColumnNames = { "query_id", "status" },
            Rows =
            {
                new QueryRow { Values = { ["query_id"] = queryId, ["status"] = "STARTED" } }
            }
        };
    }

    // ── Helpers ─────────────────────────────────────────────────────────

    private static bool EvaluateWhere(QueryRow row, WhereClause where)
    {
        return where switch
        {
            SimpleWhereClause simple => EvaluateSimpleCondition(row, simple),
            CompoundWhereClause compound => EvaluateCompoundCondition(row, compound),
            _ => true
        };
    }

    private static bool EvaluateSimpleCondition(QueryRow row, SimpleWhereClause condition)
    {
        var columnValue = row[condition.Column];

        return condition.Operator switch
        {
            "=" => Equals(columnValue, condition.Value),
            "!=" or "<>" => !Equals(columnValue, condition.Value),
            "<" => CompareValues(columnValue, condition.Value) < 0,
            "<=" => CompareValues(columnValue, condition.Value) <= 0,
            ">" => CompareValues(columnValue, condition.Value) > 0,
            ">=" => CompareValues(columnValue, condition.Value) >= 0,
            "IS" => condition.Value is null && columnValue is null,
            "IS NOT" => !(condition.Value is null && columnValue is null),
            _ => true
        };
    }

    private static bool EvaluateCompoundCondition(QueryRow row, CompoundWhereClause compound)
    {
        var results = compound.Conditions.Select(c => EvaluateWhere(row, c)).ToList();

        return compound.LogicalOperator switch
        {
            "AND" => results.All(r => r),
            "OR" => results.Any(r => r),
            _ => true
        };
    }

    private static int CompareValues(object? a, object? b)
    {
        if (a == null && b == null) return 0;
        if (a == null) return -1;
        if (b == null) return 1;

        return Comparer<object>.Default.Compare(a, b);
    }

    private static List<QueryRow> ApplyGroupBy(List<QueryRow> rows, ParsedQuery query)
    {
        if (query.GroupBy == null) return rows;

        var groups = rows.GroupBy(r =>
            string.Join("|", query.GroupBy.Columns.Select(c => r[c]?.ToString() ?? "null")));

        var result = new List<QueryRow>();
        foreach (var group in groups)
        {
            var row = new QueryRow();

            // Add group key columns
            foreach (var col in query.GroupBy.Columns)
            {
                row[col] = group.First()[col];
            }

            // Apply aggregate functions from SELECT columns
            foreach (var col in query.Columns)
            {
                var expr = col.Expression.ToUpperInvariant();
                if (expr.StartsWith("COUNT"))
                    row[col.Alias ?? col.Expression] = group.Count();
                else if (expr.StartsWith("SUM"))
                    row[col.Alias ?? col.Expression] = group.Sum(r => ConvertToDouble(r[ExtractColumn(expr)]));
                else if (expr.StartsWith("AVG"))
                    row[col.Alias ?? col.Expression] = group.Average(r => ConvertToDouble(r[ExtractColumn(expr)]));
                else if (expr.StartsWith("MIN"))
                    row[col.Alias ?? col.Expression] = group.Min(r => r[ExtractColumn(expr)]);
                else if (expr.StartsWith("MAX"))
                    row[col.Alias ?? col.Expression] = group.Max(r => r[ExtractColumn(expr)]);
            }

            result.Add(row);
        }

        return result;
    }

    private static double ConvertToDouble(object? value)
    {
        return value switch
        {
            null => 0,
            int i => i,
            long l => l,
            double d => d,
            float f => f,
            decimal m => (double)m,
            string s => double.TryParse(s, out var d) ? d : 0,
            _ => 0
        };
    }

    private static string ExtractColumn(string expression)
    {
        // Extract column name from function call like COUNT(*) or SUM(amount)
        int start = expression.IndexOf('(') + 1;
        int end = expression.IndexOf(')');
        if (start > 0 && end > start)
            return expression.Substring(start, end - start).Trim();
        return expression;
    }

    private static QueryRow BuildRowFromMessage(BrokerMessage msg)
    {
        var row = new QueryRow();
        row["topic"] = msg.Topic;
        row["partition"] = msg.Partition;
        row["offset"] = msg.Offset;
        row["event_id"] = msg.EventId;

        if (msg.Headers != null)
        {
            foreach (var kvp in msg.Headers)
                row[$"header.{kvp.Key}"] = kvp.Value;
        }

        return row;
    }

    private static ExecutionPlan BuildExecutionPlan(ParsedQuery query)
    {
        var plan = new ExecutionPlan();

        plan.Nodes.Add(new PlanNode
        {
            Kind = PlanNodeKind.Scan,
            Description = $"Scan view '{query.Source}'",
            EstCost = 1.0
        });

        if (query.Where != null)
        {
            plan.Nodes.Add(new PlanNode
            {
                Kind = PlanNodeKind.Filter,
                Description = $"Filter: {query.Where.Raw}",
                EstCost = 2.0
            });
        }

        if (query.GroupBy != null)
        {
            plan.Nodes.Add(new PlanNode
            {
                Kind = PlanNodeKind.Aggregate,
                Description = $"Group by: {string.Join(", ", query.GroupBy.Columns)}",
                EstCost = 5.0
            });
        }

        if (query.OrderBy != null)
        {
            plan.Nodes.Add(new PlanNode
            {
                Kind = PlanNodeKind.Project,
                Description = $"Order by: {query.OrderBy.Column} {(query.OrderBy.Ascending ? "ASC" : "DESC")}",
                EstCost = 3.0
            });
        }

        if (query.Window != null)
        {
            plan.Nodes.Add(new PlanNode
            {
                Kind = PlanNodeKind.Window,
                Description = $"Window: {query.Window.Type} {query.Window.Duration}",
                EstCost = 10.0
            });
        }

        if (!string.IsNullOrEmpty(query.OutputTopic))
        {
            plan.Nodes.Add(new PlanNode
            {
                Kind = PlanNodeKind.Sink,
                Description = $"Sink to topic '{query.OutputTopic}'",
                EstCost = 2.0
            });
        }

        return plan;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(BeepQLQueryExecutor));
    }
}
