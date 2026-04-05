using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public async Task<OperationResult<PagedResult<SagaInstanceDto>>> GetSagaInstancesAsync(
        PaginationRequest pagination, CancellationToken ct = default)
    {
        try
        {
            var buffer = new List<SagaInstanceDto>();

            var statuses = new[]
            {
                SagaStatus.Running,
                SagaStatus.Failed,
                SagaStatus.Compensated,
                SagaStatus.Completed,
            };

            foreach (var status in statuses)
            {
                await foreach (var saga in _sagaStore
                    .ListByStatusAsync(status, ct)
                    .ConfigureAwait(false))
                {
                    buffer.Add(MapSaga(saga));
                }
            }

            var paged = buffer.Skip(pagination.Skip).Take(pagination.PageSize).ToList();
            return OperationResult<PagedResult<SagaInstanceDto>>.Ok(
                PagedResult<SagaInstanceDto>.From(paged, buffer.Count, pagination.Page, pagination.PageSize));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list saga instances");
            return OperationResult<PagedResult<SagaInstanceDto>>.Fail(
                $"Failed to retrieve saga instances: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<SagaInstanceDto>> GetSagaDetailAsync(
        string sagaId, CancellationToken ct = default)
    {
        try
        {
            var saga = await _sagaStore.LoadAsync(sagaId, ct).ConfigureAwait(false);
            if (saga is null)
                return OperationResult<SagaInstanceDto>.NotFound($"Saga '{sagaId}' not found");

            return OperationResult<SagaInstanceDto>.Ok(MapSaga(saga));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve saga {SagaId}", sagaId);
            return OperationResult<SagaInstanceDto>.Fail(
                $"Failed to retrieve saga: {ex.Message}", 500);
        }
    }

    public Task<OperationResult<bool>> CompensateSagaAsync(
        string sagaId, CancellationToken ct = default)
        => Task.FromResult(OperationResult<bool>.Fail(
            "Saga compensation must be triggered through the saga domain, not the admin API", 501));

    private static SagaInstanceDto MapSaga(SagaInstance<object> saga)
    {
        var isTerminal = saga.Status is
            SagaStatus.Completed or
            SagaStatus.Failed or
            SagaStatus.Compensated;

        return new SagaInstanceDto
        {
            SagaId        = saga.SagaId,
            SagaType      = saga.SagaName ?? "Unknown",
            Status        = saga.Status.ToString(),
            StartedAt     = saga.StartedAt,
            CompletedAt   = isTerminal ? saga.LastUpdatedAt : null,
            FailureReason = saga.FailureReason,
        };
    }
}
