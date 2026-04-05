using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    // DLQ
    public Task<OperationResult<PagedResult<DlqEntryDto>>> GetDlqEntriesAsync(int page = 1, int pageSize = 25, CancellationToken ct = default)
        => GetAsync<PagedResult<DlqEntryDto>>($"/api/dlq?page={page}&pageSize={pageSize}", ct);

    public Task<OperationResult<bool>> ReplayDlqEntryAsync(Guid entryId, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/dlq/{entryId}/replay", new { }, ct);

    public Task<OperationResult<bool>> PurgeDlqAsync(CancellationToken ct = default)
        => DeleteAsync("/api/dlq", ct);

    // Sagas
    public Task<OperationResult<PagedResult<SagaInstanceDto>>> GetSagaInstancesAsync(int page = 1, int pageSize = 25, CancellationToken ct = default)
        => GetAsync<PagedResult<SagaInstanceDto>>($"/api/sagas?page={page}&pageSize={pageSize}", ct);

    public Task<OperationResult<SagaInstanceDto>> GetSagaDetailAsync(Guid sagaId, CancellationToken ct = default)
        => GetAsync<SagaInstanceDto>($"/api/sagas/{sagaId}", ct);

    public Task<OperationResult<bool>> CompensateSagaAsync(Guid sagaId, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/sagas/{sagaId}/compensate", new { }, ct);

    // Outbox
    public Task<OperationResult<PagedResult<OutboxEntryDto>>> GetOutboxEntriesAsync(int page = 1, int pageSize = 25, CancellationToken ct = default)
        => GetAsync<PagedResult<OutboxEntryDto>>($"/api/outbox?page={page}&pageSize={pageSize}", ct);
}
