using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Wizards.Reliability;

public partial class RetryDlqWizard : BeginnerClusterScopedComponentBase
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private readonly List<string> _steps = ["Select Messages", "Retry Options", "Confirm & Retry"];
    private readonly HashSet<int> _completedSteps = [];
    private readonly HashSet<string> _selectedIds = [];

    private int _currentStep;
    private List<DlqEntryDto> _entries = [];
    private bool _loading;
    private string? _error;
    private bool _retrying;
    private int _retryProgress;
    private int _successCount;
    private string _strategy = "immediate";
    private string _delay = "5m";
    private int _maxRetries = 3;
    private bool _modifyMessage;
    private string _modifiedPayload = string.Empty;
    private bool _selectAll;

    private string DlqRoute => NavConstants.BeginnerClusterDlq(CurrentClusterId);

    private bool _isValid => _currentStep switch
    {
        0 => _selectedIds.Count > 0,
        1 => true,
        2 => true,
        _ => false
    };

    protected override async Task OnInitializedAsync()
    {
        if (!HasClusterContext)
        {
            return;
        }

        await LoadEntriesAsync().ConfigureAwait(false);
    }

    private async Task LoadEntriesAsync()
    {
        _loading = true;

        try
        {
            var result = await AdminClient.GetDlqEntriesAsync(page: 1, pageSize: 50).ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
                _entries = result.Value.Items.ToList();
        }
        catch
        {
        }
        finally
        {
            _loading = false;
        }
    }

    private void ToggleSelect(string id)
    {
        if (_selectedIds.Contains(id))
            _selectedIds.Remove(id);
        else
            _selectedIds.Add(id);

        _selectAll = _selectedIds.Count == _entries.Count;
    }

    private void OnSelectAllChanged(bool selectAll)
    {
        _selectAll = selectAll;

        if (selectAll)
        {
            foreach (var entry in _entries)
                _selectedIds.Add(entry.EntryId);

            return;
        }

        _selectedIds.Clear();
    }

    private Task OnStepChanged(int newStep)
    {
        if (newStep > _currentStep)
            _completedSteps.Add(_currentStep);

        _currentStep = newStep;
        _error = null;
        return Task.CompletedTask;
    }

    private async Task OnRetry()
    {
        _error = null;
        _retrying = true;
        _retryProgress = 0;
        _successCount = 0;

        try
        {
            foreach (var id in _selectedIds)
            {
                var result = await AdminClient.ReplayDlqEntryAsync(Guid.Parse(id)).ConfigureAwait(false);
                if (result.IsSuccess)
                    _successCount++;

                _retryProgress++;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }

            if (_successCount == _selectedIds.Count)
            {
                Snackbar.Add($"All {_successCount} messages retried successfully!", Severity.Success);
                Nav.NavigateTo(DlqRoute);
            }
            else if (_successCount > 0)
            {
                _error = $"{_successCount} succeeded, {_selectedIds.Count - _successCount} failed.";
            }
            else
            {
                _error = "All retry attempts failed.";
            }
        }
        catch (Exception ex)
        {
            _error = $"Error: {ex.Message}";
        }
        finally
        {
            _retrying = false;
        }
    }

    private void OnCancel() => Nav.NavigateTo(DlqRoute);

    private async Task OpenAdvancedAsync(string route)
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(route);
    }

    private static string FormatTime(DateTimeOffset failedAt)
        => $"{(DateTimeOffset.UtcNow - failedAt).TotalHours:F0}h ago";
}