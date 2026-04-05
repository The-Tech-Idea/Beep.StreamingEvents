using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Schemas;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public async Task<OperationResult<PagedResult<SchemaDto>>> GetSchemasAsync(
        PaginationRequest pagination, CancellationToken ct = default)
        => await _schemaService.GetSchemasAsync(pagination, ct).ConfigureAwait(false);

    public async Task<OperationResult<SchemaDto>> GetSchemaDetailAsync(
        string subject, CancellationToken ct = default)
        => await _schemaService.GetSchemaDetailAsync(subject, ct).ConfigureAwait(false);

    public async Task<OperationResult<SchemaDto>> RegisterSchemaAsync(
        SchemaRegisterViewModel vm, CancellationToken ct = default)
        => await _schemaService.RegisterSchemaAsync(vm, ct).ConfigureAwait(false);

    public async Task<OperationResult<bool>> DeleteSchemaAsync(
        string subject, CancellationToken ct = default)
        => await _schemaService.DeleteSchemaAsync(subject, ct).ConfigureAwait(false);

    public async Task<OperationResult<SchemaValidationResultDto>> ValidateSchemaAsync(
        SchemaRegisterViewModel vm, CancellationToken ct = default)
        => await _schemaService.ValidateSchemaAsync(vm, ct).ConfigureAwait(false);
}
