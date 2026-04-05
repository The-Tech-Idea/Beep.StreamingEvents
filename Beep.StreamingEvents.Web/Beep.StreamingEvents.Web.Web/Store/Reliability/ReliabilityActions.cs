using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Store.Reliability;

// DLQ
public sealed record LoadDlqAction(int Page = 1, int PageSize = 25);
public sealed record LoadDlqSuccessAction(PagedResult<DlqEntryDto> Entries);
public sealed record LoadDlqFailedAction(string Error);

public sealed record ReplayDlqEntryAction(Guid EntryId);
public sealed record ReplayDlqEntrySuccessAction(Guid EntryId);
public sealed record ReplayDlqEntryFailedAction(string Error);

public sealed record PurgeDlqAction;
public sealed record PurgeDlqSuccessAction;
public sealed record PurgeDlqFailedAction(string Error);

// Sagas
public sealed record LoadSagasAction(int Page = 1, int PageSize = 25);
public sealed record LoadSagasSuccessAction(PagedResult<SagaInstanceDto> Instances);
public sealed record LoadSagasFailedAction(string Error);

public sealed record LoadSagaDetailAction(Guid SagaId);
public sealed record LoadSagaDetailSuccessAction(SagaInstanceDto Saga);
public sealed record LoadSagaDetailFailedAction(string Error);

public sealed record CompensateSagaAction(Guid SagaId);
public sealed record CompensateSagaSuccessAction(Guid SagaId);
public sealed record CompensateSagaFailedAction(string Error);

// Outbox
public sealed record LoadOutboxAction(int Page = 1, int PageSize = 25);
public sealed record LoadOutboxSuccessAction(PagedResult<OutboxEntryDto> Entries);
public sealed record LoadOutboxFailedAction(string Error);

// ── SignalR push ──────────────────────────────────────────────────────────────
public sealed record PushDlqAlertAction(DlqAlertViewModel Alert);
