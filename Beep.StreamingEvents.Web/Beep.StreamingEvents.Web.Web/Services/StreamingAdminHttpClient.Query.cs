using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    public Task<OperationResult<QueryResultDto>> ExecuteQueryAsync(string ql, CancellationToken ct = default)
        => PostAsync<ExecuteQueryViewModel, QueryResultDto>("/api/v1/query", new ExecuteQueryViewModel { Ql = ql }, ct);

    public Task<OperationResult<ExecutionPlanDto>> ExplainQueryAsync(string ql, CancellationToken ct = default)
        => PostAsync<ExecuteQueryViewModel, ExecutionPlanDto>("/api/v1/query/explain", new ExecuteQueryViewModel { Ql = ql }, ct);

    public Task<OperationResult<IReadOnlyList<ContinuousQueryDto>>> ListContinuousQueriesAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<ContinuousQueryDto>>("/api/v1/query/continuous", ct);

    public Task<OperationResult<bool>> DropContinuousQueryAsync(string queryId, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/query/continuous/{Uri.EscapeDataString(queryId)}", ct);
}
