using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Constants;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    // DLQ
    public Task<OperationResult<PagedResult<DlqEntryDto>>> GetDlqEntriesAsync(int page = 1, int pageSize = 25, CancellationToken ct = default)
        => GetAsync<PagedResult<DlqEntryDto>>($"/{ApiRouteConstants.Dlq}?page={page}&pageSize={pageSize}", ct);

    public Task<OperationResult<bool>> ReplayDlqEntryAsync(Guid entryId, CancellationToken ct = default)
        => PostAsync<object, bool>($"/{ApiRouteConstants.Dlq}/{entryId}/replay", new { }, ct);

    public Task<OperationResult<bool>> PurgeDlqAsync(CancellationToken ct = default)
        => DeleteAsync($"/{ApiRouteConstants.Dlq}", ct);

    // Sagas
    public Task<OperationResult<PagedResult<SagaInstanceDto>>> GetSagaInstancesAsync(int page = 1, int pageSize = 25, CancellationToken ct = default)
        => GetAsync<PagedResult<SagaInstanceDto>>($"/{ApiRouteConstants.Sagas}?page={page}&pageSize={pageSize}", ct);

    public Task<OperationResult<SagaInstanceDto>> GetSagaDetailAsync(Guid sagaId, CancellationToken ct = default)
        => GetAsync<SagaInstanceDto>($"/{ApiRouteConstants.Sagas}/{sagaId}", ct);

    public Task<OperationResult<bool>> CompensateSagaAsync(Guid sagaId, CancellationToken ct = default)
        => PostAsync<object, bool>($"/{ApiRouteConstants.Sagas}/{sagaId}/compensate", new { }, ct);

    // Outbox
    public Task<OperationResult<PagedResult<OutboxEntryDto>>> GetOutboxEntriesAsync(int page = 1, int pageSize = 25, CancellationToken ct = default)
        => GetAsync<PagedResult<OutboxEntryDto>>($"/{ApiRouteConstants.Outbox}?page={page}&pageSize={pageSize}", ct);
}
