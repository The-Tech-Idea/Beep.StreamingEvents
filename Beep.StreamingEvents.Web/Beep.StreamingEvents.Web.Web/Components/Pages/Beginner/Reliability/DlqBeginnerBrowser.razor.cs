using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;
using Beep.StreamingEvents.Web.Web.Services.Beginner;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.Reliability;

public partial class DlqBeginnerBrowser : BeginnerClusterScopedComponentBase
{
    [Inject] private IBeginnerDlqPageService PageService { get; set; } = default!;
    [Inject] private IBeginnerDlqDomainService DomainService { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;

    private List<DlqEntryDto> _entries = [];
    private BeginnerDlqViewState _viewState = new(
        new BeginnerDlqSummary(
            Kicker: "Loading",
            Title: "Checking failed messages",
            Description: "We are loading the failed-message queue now.",
            Color: Color.Primary,
            ActionText: "Open reliability overview",
            ActionRoute: NavConstants.BeginnerReliability,
            AffectedTopicCount: 0,
            HighestRetryCount: 0),
        new BeginnerDlqEmptyState(
            Title: "No failed messages",
            Description: "Everything is running smoothly! All messages have been processed successfully."));
    private bool _loading;
    private string? _error;

    private BeginnerDlqViewState ViewState => _viewState;

    protected override async Task OnInitializedAsync()
        => await LoadDlqAsync().ConfigureAwait(false);

    private async Task ReloadAsync()
        => await LoadDlqAsync().ConfigureAwait(false);

    private async Task LoadDlqAsync()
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

    private async Task RetryEntry(DlqEntryDto entry)
    {
        var replayResult = await PageService.ReplayEntryAsync(entry.EntryId).ConfigureAwait(false);
        if (replayResult.Succeeded)
        {
            Snackbar.Add("Message retried successfully!", Severity.Success);
            await LoadDlqAsync().ConfigureAwait(false);
            return;
        }

        Snackbar.Add(replayResult.ErrorMessage ?? "Retry failed.", Severity.Error);
    }

    private async Task DiscardEntry(DlqEntryDto entry)
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Discard Message",
            "This will permanently remove the failed message. Continue?",
            yesText: "Discard",
            cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed != true)
        {
            return;
        }

        Snackbar.Add("Message discarded.", Severity.Info);
        _entries.Remove(entry);
        _viewState = DomainService.BuildViewState(_entries, CurrentClusterId, loadFailed: false);
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);
    }

    private void OpenReliabilityOverview()
        => Nav.NavigateTo(ViewState.Summary.ActionRoute);

    private async Task OpenAdvancedDlqAsync()
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(NavConstants.Dlq);
    }

    private string FormatTime(DateTimeOffset failedAt)
        => DomainService.FormatRelativeTime(failedAt);
}