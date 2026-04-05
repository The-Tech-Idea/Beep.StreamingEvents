using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Store.Schema;

public sealed record LoadSchemasAction(int Page = 1, int PageSize = 25);
public sealed record LoadSchemasSuccessAction(PagedResult<SchemaDto> Items);
public sealed record LoadSchemasFailedAction(string Error);

public sealed record LoadSchemaDetailAction(string Subject, int Version);
public sealed record LoadSchemaDetailSuccessAction(SchemaDto Schema);
public sealed record LoadSchemaDetailFailedAction(string Error);

public sealed record RegisterSchemaAction(SchemaRegisterViewModel Vm);
public sealed record RegisterSchemaSuccessAction(SchemaDto Schema);
public sealed record RegisterSchemaFailedAction(string Error);

public sealed record DeleteSchemaAction(string Subject, int Version);
public sealed record DeleteSchemaSuccessAction(string Subject, int Version);
public sealed record DeleteSchemaFailedAction(string Error);

public sealed record ValidateSchemaAction(SchemaRegisterViewModel Vm);
public sealed record ValidateSchemaSuccessAction(SchemaValidationResultDto Result);
public sealed record ValidateSchemaFailedAction(string Error);

public sealed record SelectSchemaAction(SchemaDto? Schema);

// ── SignalR push ──────────────────────────────────────────────────────────────
public sealed record PushSchemaCompatAlertAction(SchemaCompatAlertViewModel Alert);
