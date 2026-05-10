using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Consumers;

public sealed partial class ConsumerGroupDetail
{
    [Parameter] public string GroupId { get; set; } = string.Empty;

    [Parameter]
    [SupplyParameterFromQuery(Name = "topic")]
    public string? TopicName { get; set; }

    [Parameter]
    [SupplyParameterFromQuery(Name = "cluster")]
    public string? ClusterId { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private ConsumerGroupDetailDto? _group;
    private bool _showResetDialog;
    private bool _isLoading;
    private string? _error;
    private string ConsumerGroupsRoute => string.IsNullOrWhiteSpace(TopicName)
        ? NavConstants.ConsumersForCluster(ClusterId)
        : NavConstants.TopicConsumers(TopicName, ClusterId);

    private List<BreadcrumbItem> _breadcrumbs =>
        BreadcrumbFactory.ConsumerGroupDetail(GroupId, TopicName, ClusterId);

    private readonly TableGroupDefinition<PartitionLagDto> _groupDef = new()
    {
        GroupName = "Topic",
        Indentation = false,
        Expandable = true,
        IsInitiallyExpanded = true,
        Selector = p => p.Topic
    };

    private long MaxPartitionLag =>
        _group?.PartitionLags.Count > 0
            ? Math.Max(1, _group.PartitionLags.Max(p => p.Lag))
            : 10_000;

    private IReadOnlyList<string> TopicList =>
        (_group?.PartitionLags
            .Select(p => p.Topic)
            .Distinct()
            .ToList() as IReadOnlyList<string>) ?? [];

    protected override async Task OnParametersSetAsync()
    {
        await LoadConsumerAsync().ConfigureAwait(false);
    }

    private async Task LoadConsumerAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetConsumerGroupDetailAsync(GroupId).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _group = null;
                _error = result.ErrorMessage ?? $"Failed to load consumer group '{GroupId}'";
                return;
            }

            _group = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task CloseResetDialog()
    {
        _showResetDialog = false;
        await LoadConsumerAsync().ConfigureAwait(false);
    }

    private static Color StateColor(string state) => ConsumerGroupPageHelpers.StateColor(state);

    private static string DisplayState(string state) => ConsumerGroupPageHelpers.DisplayState(state);

    private static string FormatObservedAt(DateTimeOffset observedAt) => observedAt.ToLocalTime().ToString("g");

    private static string FormatTransitionSummary(ConsumerGroupStateTransitionDto transition)
        => $"Members {transition.MemberCount} • Lag {transition.TotalLag:N0}";

    private static string TimelineMarkerClass(string state) => ConsumerGroupPageHelpers.NormalizeState(state) switch
    {
        "Stable" => "consumer-state-timeline__marker--success",
        "Rebalancing" => "consumer-state-timeline__marker--warning",
        "Dead" => "consumer-state-timeline__marker--error",
        _ => "consumer-state-timeline__marker--default",
    };

    private static Color LagTextColor(long lag) =>
        lag == 0 ? Color.Success : lag <= 1_000 ? Color.Warning : Color.Error;
}
