using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Store.Messages;

public sealed record LoadMessagesAction(string TopicName, MessageFilterViewModel Filter, bool Append = false);
public sealed record LoadMessagesSuccessAction(PagedResult<MessageDto> Items, bool Append = false);
public sealed record LoadMessagesFailedAction(string Error);

public sealed record ProduceMessageAction(ProduceMessageViewModel Vm);
public sealed record ProduceMessageSuccessAction;
public sealed record ProduceMessageFailedAction(string Error);

public sealed record SetMessageFilterAction(MessageFilterViewModel Filter);
public sealed record SetTailingAction(bool IsTailing);
