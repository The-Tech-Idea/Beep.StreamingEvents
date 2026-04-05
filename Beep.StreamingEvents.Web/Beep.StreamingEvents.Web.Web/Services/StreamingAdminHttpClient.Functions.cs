using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    public Task<OperationResult<IReadOnlyList<FunctionSummaryDto>>> ListFunctionsAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<FunctionSummaryDto>>("/api/v1/functions", ct);

    public Task<OperationResult<FunctionDetailDto>> GetFunctionStatusAsync(string name, CancellationToken ct = default)
        => GetAsync<FunctionDetailDto>($"/api/v1/functions/{Uri.EscapeDataString(name)}", ct);

    public Task<OperationResult<FunctionDetailDto>> DeployFunctionAsync(DeployFunctionViewModel vm, CancellationToken ct = default)
        => PostAsync<DeployFunctionViewModel, FunctionDetailDto>("/api/v1/functions", vm, ct);

    public Task<OperationResult<bool>> StartFunctionAsync(string name, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/v1/functions/{Uri.EscapeDataString(name)}/start", new { }, ct);

    public Task<OperationResult<bool>> StopFunctionAsync(string name, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/v1/functions/{Uri.EscapeDataString(name)}/stop", new { }, ct);

    public Task<OperationResult<bool>> PauseFunctionAsync(string name, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/v1/functions/{Uri.EscapeDataString(name)}/pause", new { }, ct);

    public Task<OperationResult<bool>> ResumeFunctionAsync(string name, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/v1/functions/{Uri.EscapeDataString(name)}/resume", new { }, ct);

    public Task<OperationResult<bool>> DeleteFunctionAsync(string name, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/functions/{Uri.EscapeDataString(name)}", ct);
}
