using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Store.Consumers;

public sealed record LoadConsumersAction(int Page = 1, int PageSize = 25, string? Search = null, string? StateFilter = null);
public sealed record LoadConsumersSuccessAction(PagedResult<ConsumerGroupSummaryDto> Groups);
public sealed record LoadConsumersFailedAction(string Error);

public sealed record LoadConsumerDetailAction(string GroupId);
public sealed record LoadConsumerDetailSuccessAction(ConsumerGroupDetailDto Group);
public sealed record LoadConsumerDetailFailedAction(string Error);

public sealed record ResetOffsetAction(string GroupId, ResetOffsetViewModel Vm);
public sealed record ResetOffsetSuccessAction(string GroupId);
public sealed record ResetOffsetFailedAction(string Error);

public sealed record DeleteConsumerGroupAction(string GroupId);
public sealed record DeleteConsumerGroupSuccessAction(string GroupId);
public sealed record DeleteConsumerGroupFailedAction(string Error);

public sealed record SelectConsumerGroupAction(ConsumerGroupDetailDto? Group);

// ── SignalR push ──────────────────────────────────────────────────────────────
public sealed record PushConsumerLagUpdateAction(ConsumerLagUpdateViewModel Update);
