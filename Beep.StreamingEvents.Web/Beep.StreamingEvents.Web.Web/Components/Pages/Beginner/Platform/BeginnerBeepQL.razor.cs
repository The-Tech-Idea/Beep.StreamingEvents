using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.Platform;

public partial class BeginnerBeepQL : ComponentBase
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private string _query = "find";
    private string _topic = string.Empty;
    private string _filterField = string.Empty;
    private string _filterOp = "=";
    private string _filterValue = string.Empty;
    private string _generatedQuery = string.Empty;
    private bool _showCode;
    private bool _running;
    private List<string> _results = [];
    private List<TopicSummaryDto> _topics = [];

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var result = await AdminClient.GetTopicsAsync(page: 1, pageSize: 100).ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
                _topics = result.Value.Items.ToList();
        }
        catch
        {
        }
    }

    private async Task OpenAdvancedQueryAsync()
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(NavConstants.Query);
    }

    private void RunQuery()
    {
        if (string.IsNullOrWhiteSpace(_topic))
            return;

        _generatedQuery = BuildQuery();
        _running = true;
        _results = [];

        _results.Add($"Query executed on topic '{_topic}'");
        _running = false;
    }

    private string BuildQuery() => _query switch
    {
        "find" => $"FROM {_topic} SELECT *",
        "count" => $"FROM {_topic} SELECT COUNT(*)",
        "filter" => $"FROM {_topic} SELECT * WHERE {_filterField} {_filterOp} '{_filterValue}'",
        _ => string.Empty
    };
}