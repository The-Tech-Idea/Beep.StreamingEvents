using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Constants;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    public Task<OperationResult<PagedResult<SchemaDto>>> GetSchemasAsync(int page = 1, int pageSize = 25, CancellationToken ct = default)
        => GetAsync<PagedResult<SchemaDto>>($"/{ApiRouteConstants.Schemas}?page={page}&pageSize={pageSize}", ct);

    public Task<OperationResult<SchemaDto>> GetSchemaDetailAsync(string subject, int version, CancellationToken ct = default)
        => GetAsync<SchemaDto>($"/{ApiRouteConstants.Schemas}/{Uri.EscapeDataString(subject)}/{version}", ct);

    public Task<OperationResult<SchemaDto>> RegisterSchemaAsync(SchemaRegisterViewModel vm, CancellationToken ct = default)
        => PostAsync<SchemaRegisterViewModel, SchemaDto>($"/{ApiRouteConstants.Schemas}", vm, ct);

    public Task<OperationResult<bool>> DeleteSchemaAsync(string subject, int version, CancellationToken ct = default)
        => DeleteAsync($"/{ApiRouteConstants.Schemas}/{Uri.EscapeDataString(subject)}/{version}", ct);

    public Task<OperationResult<SchemaValidationResultDto>> ValidateSchemaAsync(SchemaRegisterViewModel vm, CancellationToken ct = default)
        => PostAsync<SchemaRegisterViewModel, SchemaValidationResultDto>($"/{ApiRouteConstants.Schemas}/validate", vm, ct);
}
