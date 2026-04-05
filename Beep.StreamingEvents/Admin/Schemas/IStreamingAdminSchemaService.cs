using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Schemas;

public interface IStreamingAdminSchemaService
{
    Task<OperationResult<PagedResult<SchemaDto>>> GetSchemasAsync(PaginationRequest pagination, CancellationToken ct = default);
    Task<OperationResult<SchemaDto>> GetSchemaDetailAsync(string subject, CancellationToken ct = default);
    Task<OperationResult<SchemaDto>> RegisterSchemaAsync(SchemaRegisterViewModel vm, CancellationToken ct = default);
    Task<OperationResult<bool>> DeleteSchemaAsync(string subject, CancellationToken ct = default);
    Task<OperationResult<SchemaValidationResultDto>> ValidateSchemaAsync(SchemaRegisterViewModel vm, CancellationToken ct = default);
}