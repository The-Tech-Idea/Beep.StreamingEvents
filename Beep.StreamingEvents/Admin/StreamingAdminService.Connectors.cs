using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Connectors;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    // ─── Phase 4b – Connectors ──────────────────────────────────────────────

    public async Task<OperationResult<IReadOnlyList<ConnectorSummaryDto>>> ListConnectorsAsync(
        CancellationToken ct = default)
    {
        if (_connectorManager is null)
            return OperationResult<IReadOnlyList<ConnectorSummaryDto>>.Fail(
                "Connector framework is not configured", 501);

        try
        {
            var states = _connectorManager.ListConnectors();
            var dtos = states.Select(s => new ConnectorSummaryDto
            {
                Name             = s.Name,
                Type             = s.Type,
                Direction        = s.Direction,
                Topic            = s.Topic,
                Status           = s.Status.ToString(),
                TaskCount        = s.TaskCount,
                RecordsProcessed = s.RecordsProcessed,
                RecordsFailed    = s.RecordsFailed,
                StartedAt        = s.StartedAt,
                LastActivity     = s.LastActivity,
            }).ToList();

            return OperationResult<IReadOnlyList<ConnectorSummaryDto>>.Ok(dtos);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list connectors");
            return OperationResult<IReadOnlyList<ConnectorSummaryDto>>.Fail(
                $"Failed to list connectors: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<ConnectorDetailDto>> GetConnectorStatusAsync(
        string connectorName, CancellationToken ct = default)
    {
        if (_connectorManager is null)
            return OperationResult<ConnectorDetailDto>.Fail("Connector framework is not configured", 501);

        try
        {
            var state = _connectorManager.GetConnectorState(connectorName);
            if (state is null)
                return OperationResult<ConnectorDetailDto>.Fail($"Connector '{connectorName}' not found", 404);

            var dto = new ConnectorDetailDto
            {
                Name             = state.Name,
                Type             = state.Type,
                Direction        = state.Direction,
                Topic            = state.Topic,
                Status           = state.Status.ToString(),
                TaskCount        = state.TaskCount,
                RecordsProcessed = state.RecordsProcessed,
                RecordsFailed    = state.RecordsFailed,
                ErrorMessage     = state.ErrorMessage,
                StartedAt        = state.StartedAt,
                LastActivity     = state.LastActivity,
                IsDegraded       = state.IsDegraded,
                LastDiagnosticCode = state.LastDiagnosticCode,
                LastDiagnosticMessage = state.LastDiagnosticMessage,
                LastDiagnosticAt = state.LastDiagnosticAt,
                OffsetResumeFallbackCount = state.OffsetResumeFallbackCount,
                LastAssignedPartition = state.LastAssignedPartition,
            };

            return OperationResult<ConnectorDetailDto>.Ok(dto);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get connector status for {Name}", connectorName);
            return OperationResult<ConnectorDetailDto>.Fail(
                $"Failed to get connector status: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<ConnectorSummaryDto>> CreateConnectorAsync(
        CreateConnectorViewModel vm, CancellationToken ct = default)
    {
        if (_connectorManager is null)
            return OperationResult<ConnectorSummaryDto>.Fail("Connector framework is not configured", 501);

        try
        {
            var config = new ConnectorConfig
            {
                ConnectorName  = vm.ConnectorName,
                ConnectorClass = vm.ConnectorClass,
                Topic          = vm.Topic,
                TasksMax       = vm.TasksMax,
                Properties     = vm.Properties ?? new Dictionary<string, string>(),
            };

            await _connectorManager.DeployAsync(config, ct).ConfigureAwait(false);

            var state = _connectorManager.GetConnectorState(vm.ConnectorName);
            var dto = new ConnectorSummaryDto
            {
                Name             = state!.Name,
                Type             = state.Type,
                Direction        = state.Direction,
                Topic            = state.Topic,
                Status           = state.Status.ToString(),
                TaskCount        = state.TaskCount,
                RecordsProcessed = state.RecordsProcessed,
                RecordsFailed    = state.RecordsFailed,
                StartedAt        = state.StartedAt,
                LastActivity     = state.LastActivity,
            };

            return OperationResult<ConnectorSummaryDto>.Ok(dto);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create connector {Name}", vm.ConnectorName);
            return OperationResult<ConnectorSummaryDto>.Fail(
                $"Failed to create connector: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> DeleteConnectorAsync(
        string connectorName, CancellationToken ct = default)
    {
        if (_connectorManager is null)
            return OperationResult<bool>.Fail("Connector framework is not configured", 501);

        try
        {
            await _connectorManager.DeleteAsync(connectorName, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete connector {Name}", connectorName);
            return OperationResult<bool>.Fail($"Failed to delete connector: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> PauseConnectorAsync(
        string connectorName, CancellationToken ct = default)
    {
        if (_connectorManager is null)
            return OperationResult<bool>.Fail("Connector framework is not configured", 501);

        try
        {
            await _connectorManager.PauseAsync(connectorName, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to pause connector {Name}", connectorName);
            return OperationResult<bool>.Fail($"Failed to pause connector: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> ResumeConnectorAsync(
        string connectorName, CancellationToken ct = default)
    {
        if (_connectorManager is null)
            return OperationResult<bool>.Fail("Connector framework is not configured", 501);

        try
        {
            await _connectorManager.ResumeAsync(connectorName, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to resume connector {Name}", connectorName);
            return OperationResult<bool>.Fail($"Failed to resume connector: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> RestartConnectorAsync(
        string connectorName, CancellationToken ct = default)
    {
        if (_connectorManager is null)
            return OperationResult<bool>.Fail("Connector framework is not configured", 501);

        try
        {
            await _connectorManager.RestartAsync(connectorName, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to restart connector {Name}", connectorName);
            return OperationResult<bool>.Fail($"Failed to restart connector: {ex.Message}", 500);
        }
    }

    public Task<OperationResult<IReadOnlyList<ConnectorTypeDto>>> GetConnectorTypesAsync(
        CancellationToken ct = default)
    {
        if (_connectorManager is null)
            return Task.FromResult(OperationResult<IReadOnlyList<ConnectorTypeDto>>.Fail(
                "Connector framework is not configured", 501));

        try
        {
            var types = _connectorManager.GetRegisteredTypes();
            var dtos = types.Select(t => new ConnectorTypeDto
            {
                Name        = t.Name,
                Direction   = t.Direction,
                Description = t.Description,
            }).ToList();

            return Task.FromResult(OperationResult<IReadOnlyList<ConnectorTypeDto>>.Ok(
                (IReadOnlyList<ConnectorTypeDto>)dtos));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list connector types");
            return Task.FromResult(OperationResult<IReadOnlyList<ConnectorTypeDto>>.Fail(
                $"Failed to list connector types: {ex.Message}", 500));
        }
    }

    // ── C7: Connector Health Admin ───────────────────────────────────────

    public async Task<OperationResult<ConnectorHealthDto>> GetConnectorHealthAsync(
        CancellationToken ct = default)
    {
        if (_connectorManager is null)
            return OperationResult<ConnectorHealthDto>.Fail(
                "Connector framework is not configured", 501);

        try
        {
            var report = await _connectorManager.GetHealthAsync(ct).ConfigureAwait(false);
            var entries = report.Entries.Select(e => new ConnectorHealthEntryDto
            {
                Name              = e.Name,
                Direction         = e.Direction,
                Status            = e.Status.ToString(),
                RecordsProcessed  = e.RecordsProcessed,
                RecordsFailed     = e.RecordsFailed,
                ConsecutiveErrors = e.ConsecutiveErrors,
                LastActivity      = e.LastActivity,
                ErrorMessage      = e.ErrorMessage,
                IsDegraded        = e.IsDegraded,
                LastDiagnosticCode = e.LastDiagnosticCode,
                LastDiagnosticMessage = e.LastDiagnosticMessage,
                LastDiagnosticAt  = e.LastDiagnosticAt,
                OffsetResumeFallbackCount = e.OffsetResumeFallbackCount,
                LastAssignedPartition = e.LastAssignedPartition,
            }).ToList();

            var dto = new ConnectorHealthDto
            {
                TotalConnectors   = report.TotalConnectors,
                RunningConnectors = report.RunningConnectors,
                FailedConnectors  = report.FailedConnectors,
                PausedConnectors  = report.PausedConnectors,
                DegradedConnectors = report.DegradedConnectors,
                Entries           = entries,
            };

            return OperationResult<ConnectorHealthDto>.Ok(dto);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get connector health");
            return OperationResult<ConnectorHealthDto>.Fail(
                $"Failed to get connector health: {ex.Message}", 500);
        }
    }
}
