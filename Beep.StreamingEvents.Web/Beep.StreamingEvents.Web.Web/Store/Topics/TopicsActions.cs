using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Store.Topics;

public sealed record LoadTopicsAction(int Page = 1, int PageSize = 25, string? Search = null);
public sealed record LoadTopicsSuccessAction(PagedResult<TopicSummaryDto> Items);
public sealed record LoadTopicsFailedAction(string Error);

public sealed record LoadTopicDetailAction(string TopicName);
public sealed record LoadTopicDetailSuccessAction(TopicDetailDto Topic);
public sealed record LoadTopicDetailFailedAction(string Error);

public sealed record CreateTopicAction(TopicCreateViewModel Vm);
public sealed record CreateTopicSuccessAction(TopicDetailDto Topic);
public sealed record CreateTopicFailedAction(string Error);

public sealed record DeleteTopicAction(string TopicName);
public sealed record DeleteTopicSuccessAction(string TopicName);
public sealed record DeleteTopicFailedAction(string Error);

public sealed record SelectTopicAction(TopicDetailDto? Topic);
public sealed record UpdateTopicConfigAction(string TopicName, Dictionary<string, string> Config);
public sealed record UpdateTopicConfigSuccessAction(TopicDetailDto Topic);
public sealed record UpdateTopicConfigFailedAction(string Error);
