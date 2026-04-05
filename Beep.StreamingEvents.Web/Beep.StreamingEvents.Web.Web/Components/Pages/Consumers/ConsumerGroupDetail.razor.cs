using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Consumers;

public sealed partial class ConsumerGroupDetail
{
    [Parameter] public string GroupId { get; set; } = string.Empty;

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private ConsumerGroupDetailDto? _group;
    private bool _showResetDialog;
    private bool _isLoading;
    private string? _error;

    private List<BreadcrumbItem> _breadcrumbs =>
    [
        new("Home", "/"),
        new("Consumer Groups", "/consumers"),
        new(GroupId, null, disabled: true)
    ];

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
        await LoadConsumerAsync();
    }

    private async Task LoadConsumerAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetConsumerGroupDetailAsync(GroupId);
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
        await LoadConsumerAsync();
    }

    private static Color StateColor(string state) => state switch
    {
        "Stable" => Color.Success,
        "Rebalancing" => Color.Warning,
        "Dead" => Color.Error,
        "Empty" => Color.Default,
        _ => Color.Default
    };

    private static Color LagTextColor(long lag) =>
        lag == 0 ? Color.Success : lag <= 1_000 ? Color.Warning : Color.Error;
}
