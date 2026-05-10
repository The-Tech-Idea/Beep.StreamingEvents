using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;
using Beep.StreamingEvents.Web.Web.Services.Beginner;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.Reliability;

public partial class OutboxBeginnerMonitor : BeginnerClusterScopedComponentBase
{
    [Inject] private IBeginnerOutboxPageService PageService { get; set; } = default!;
    [Inject] private IBeginnerOutboxDomainService DomainService { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;

    private List<OutboxEntryDto> _entries = [];
    private BeginnerOutboxViewState _viewState = new(
        new BeginnerOutboxSummary(
            Kicker: "Loading",
            Title: "Checking delivery backlog",
            Description: "We are loading the outbox delivery view now.",
            Color: Color.Primary,
            ActionText: "Open reliability overview",
            ActionRoute: NavConstants.BeginnerReliability,
            PendingCount: 0,
            DeliveredCount: 0,
            FailedCount: 0,
            AffectedTopicCount: 0),
        new BeginnerOutboxEmptyState(
            Title: "Outbox is clear",
            Description: "All messages have been sent successfully."));
    private bool _loading;
    private string? _error;

    private BeginnerOutboxViewState ViewState => _viewState;

    protected override async Task OnInitializedAsync()
        => await LoadOutboxAsync().ConfigureAwait(false);

    private async Task ReloadAsync()
        => await LoadOutboxAsync().ConfigureAwait(false);

    private async Task LoadOutboxAsync()
    {
        _loading = true;
        _error = null;

        if (!HasClusterContext)
        {
            _loading = false;
            return;
        }

        try
        {
            _entries = (await PageService.LoadEntriesAsync().ConfigureAwait(false)).ToList();
            _viewState = DomainService.BuildViewState(_entries, CurrentClusterId, loadFailed: false);
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _entries = [];
            _viewState = DomainService.BuildViewState(_entries, CurrentClusterId, loadFailed: true);
        }
        finally
        {
            _loading = false;
        }
    }

    private void OpenReliabilityOverview()
        => Nav.NavigateTo(ViewState.Summary.ActionRoute);

    private async Task OpenAdvancedOutboxAsync()
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(NavConstants.Outbox);
    }

    private Color GetStatusColor(string? status)
        => DomainService.GetStatusColor(status);

    private string FormatTime(DateTimeOffset queuedAt)
        => DomainService.FormatRelativeTime(queuedAt);
}