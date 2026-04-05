using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Observability;

public sealed partial class AlertRulesPage
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private bool _showCreate;
    private bool _isLoading;
    private string? _error;
    private IReadOnlyList<AlertRuleDto> _alertRules = [];

    protected override async Task OnInitializedAsync()
    {
        await LoadAlertRulesAsync();
    }

    private void OpenCreate() => _showCreate = true;

    private async Task CloseCreate(bool saved)
    {
        _showCreate = false;
        if (saved)
        {
            Snackbar.Add("Alert rule created.", Severity.Success);
            await LoadAlertRulesAsync();
        }
    }

    private async Task ToggleMute(AlertRuleDto rule)
    {
        var result = await AdminClient.ToggleAlertMuteAsync(rule.RuleId);
        if (!result.IsSuccess || result.Value is null)
        {
            _error = result.ErrorMessage ?? "Failed to update alert rule";
            return;
        }

        _alertRules = _alertRules
            .Select(current => current.RuleId == result.Value.RuleId ? result.Value : current)
            .ToList();

        Snackbar.Add(result.Value.IsMuted ? $"{rule.Name} muted." : $"{rule.Name} unmuted.", Severity.Info);
    }

    private async Task LoadAlertRulesAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetAlertRulesAsync();
            if (!result.IsSuccess || result.Value is null)
            {
                _alertRules = [];
                _error = result.ErrorMessage ?? "Failed to load alert rules";
                return;
            }

            _alertRules = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private static MudBlazor.Color SeverityColor(string severity) => severity switch
    {
        "Critical" => MudBlazor.Color.Error,
        "Warning"  => MudBlazor.Color.Warning,
        _          => MudBlazor.Color.Info
    };
}
