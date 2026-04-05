using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    public Task<OperationResult<IReadOnlyList<ConnectorSummaryDto>>> ListConnectorsAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<ConnectorSummaryDto>>("/api/v1/connectors", ct);

    public Task<OperationResult<ConnectorDetailDto>> GetConnectorStatusAsync(string name, CancellationToken ct = default)
        => GetAsync<ConnectorDetailDto>($"/api/v1/connectors/{Uri.EscapeDataString(name)}", ct);

    public Task<OperationResult<ConnectorDetailDto>> CreateConnectorAsync(CreateConnectorViewModel vm, CancellationToken ct = default)
        => PostAsync<CreateConnectorViewModel, ConnectorDetailDto>("/api/v1/connectors", vm, ct);

    public Task<OperationResult<bool>> DeleteConnectorAsync(string name, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/connectors/{Uri.EscapeDataString(name)}", ct);

    public Task<OperationResult<bool>> PauseConnectorAsync(string name, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/v1/connectors/{Uri.EscapeDataString(name)}/pause", new { }, ct);

    public Task<OperationResult<bool>> ResumeConnectorAsync(string name, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/v1/connectors/{Uri.EscapeDataString(name)}/resume", new { }, ct);

    public Task<OperationResult<bool>> RestartConnectorAsync(string name, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/v1/connectors/{Uri.EscapeDataString(name)}/restart", new { }, ct);

    public Task<OperationResult<IReadOnlyList<ConnectorTypeDto>>> GetConnectorTypesAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<ConnectorTypeDto>>("/api/v1/connectors/types", ct);
}
