using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.BeepQL;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    // ── Optional Phase 10 service ─────────────────────────────────────────

    private IQueryExecutor? _queryExecutor;

    /// <summary>Wire the BeepQL query executor.</summary>
    public void SetQueryExecutor(IQueryExecutor queryExecutor)
        => _queryExecutor = queryExecutor;

    // ═══════════════════════════════════════════════════════════════════════
    //  Execute Query
    // ═══════════════════════════════════════════════════════════════════════

    public async Task<OperationResult<QueryResultDto>> ExecuteQueryAsync(
        string ql, CancellationToken ct = default)
    {
        if (_queryExecutor is null)
            return OperationResult<QueryResultDto>.Fail("Query engine not configured.", 501);

        if (string.IsNullOrWhiteSpace(ql))
            return OperationResult<QueryResultDto>.Fail("Query text is required.", 400);

        var result = await _queryExecutor.ExecuteAsync(ql, ct).ConfigureAwait(false);

        var dto = new QueryResultDto
        {
            ColumnNames  = result.ColumnNames,
            Rows         = result.Rows.Select(r => r.Values).ToList(),
            Mode         = result.Mode.ToString().ToLowerInvariant(),
            ElapsedMs    = result.ElapsedMs,
            ErrorMessage = result.ErrorMessage
        };

        return result.IsSuccess
            ? OperationResult<QueryResultDto>.Ok(dto)
            : OperationResult<QueryResultDto>.Fail(result.ErrorMessage!, 400);
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Explain Query
    // ═══════════════════════════════════════════════════════════════════════

    public Task<OperationResult<ExecutionPlanDto>> ExplainQueryAsync(
        string ql, CancellationToken ct = default)
    {
        if (_queryExecutor is null)
            return Task.FromResult(OperationResult<ExecutionPlanDto>.Fail("Query engine not configured.", 501));

        if (string.IsNullOrWhiteSpace(ql))
            return Task.FromResult(OperationResult<ExecutionPlanDto>.Fail("Query text is required.", 400));

        try
        {
            var plan = _queryExecutor.Explain(ql);
            var dto = new ExecutionPlanDto
            {
                Steps = plan.Nodes.Select((n, i) => new PlanStepDto
                {
                    Step        = i + 1,
                    Operation   = n.Kind.ToString(),
                    Description = n.Description,
                    EstCost     = n.EstCost
                }).ToList()
            };
            return Task.FromResult(OperationResult<ExecutionPlanDto>.Ok(dto));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Task.FromResult(OperationResult<ExecutionPlanDto>.Fail(ex.Message, 400));
        }
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Continuous Queries
    // ═══════════════════════════════════════════════════════════════════════

    public Task<OperationResult<IReadOnlyList<ContinuousQueryDto>>> ListContinuousQueriesAsync(
        CancellationToken ct = default)
    {
        if (_queryExecutor is null)
            return Task.FromResult(OperationResult<IReadOnlyList<ContinuousQueryDto>>.Fail(
                "Query engine not configured.", 501));

        var queries = _queryExecutor.ListContinuousQueries();
        var dtos = queries.Select(q => new ContinuousQueryDto
        {
            QueryId     = q.QueryId,
            Name        = q.Name,
            QueryText   = q.QueryText,
            Kind        = q.Kind.ToString(),
            OutputTopic = q.OutputTopic,
            CreatedAt   = q.CreatedAt,
            Status      = q.Status.ToString()
        }).ToList();

        return Task.FromResult(OperationResult<IReadOnlyList<ContinuousQueryDto>>.Ok(
            (IReadOnlyList<ContinuousQueryDto>)dtos));
    }

    public async Task<OperationResult<bool>> DropContinuousQueryAsync(
        string name, CancellationToken ct = default)
    {
        if (_queryExecutor is null)
            return OperationResult<bool>.Fail("Query engine not configured.", 501);

        // Execute DROP via the query engine
        var dropQl = $"DROP STREAM {name}";
        var result = await _queryExecutor.ExecuteAsync(dropQl, ct).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            // Try as materialized view
            dropQl = $"DROP MATERIALIZED VIEW {name}";
            result = await _queryExecutor.ExecuteAsync(dropQl, ct).ConfigureAwait(false);
        }

        return result.IsSuccess
            ? OperationResult<bool>.Ok(true)
            : OperationResult<bool>.Fail(result.ErrorMessage!, 404);
    }
}
