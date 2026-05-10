using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Schemas;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public Task<OperationResult<PagedResult<SchemaDto>>> GetSchemasAsync(
        PaginationRequest pagination, CancellationToken ct = default)
        => _schemaService.GetSchemasAsync(pagination, ct);

    public Task<OperationResult<SchemaDto>> GetSchemaDetailAsync(
        string subject, CancellationToken ct = default)
        => _schemaService.GetSchemaDetailAsync(subject, ct);

    public Task<OperationResult<SchemaDto>> RegisterSchemaAsync(
        SchemaRegisterViewModel vm, CancellationToken ct = default)
        => _schemaService.RegisterSchemaAsync(vm, ct);

    public Task<OperationResult<bool>> DeleteSchemaAsync(
        string subject, CancellationToken ct = default)
        => _schemaService.DeleteSchemaAsync(subject, ct);

    public Task<OperationResult<SchemaValidationResultDto>> ValidateSchemaAsync(
        SchemaRegisterViewModel vm, CancellationToken ct = default)
        => _schemaService.ValidateSchemaAsync(vm, ct);
}
