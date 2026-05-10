using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.RateLimits;

public partial class RateLimitsPage
{
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.RateLimits();

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private string _clientId = string.Empty;
    private string _rlTopic = string.Empty;
    private string _tenantId = string.Empty;
    private string _schedTopic = string.Empty;
    private bool _isLoading;
    private string? _error;
    private int _activeTabIndex;
    private RateLimitConfigDto? _selectedLimit;
    private TenantQuotaDto? _selectedQuota;
    private TenantUsageDto? _selectedUsage;
    private IReadOnlyList<ScheduledMessageDto> _scheduledMessages = [];
    private string SelectedRateLimitLabel => _selectedLimit is null ? "Not loaded" : "Loaded";
    private string SelectedQuotaLabel => _selectedQuota is null ? "Not loaded" : "Loaded";
    private string SelectedUsageLabel => _selectedUsage is null ? "Not loaded" : "Loaded";
    private int ScheduledMessageCount => _scheduledMessages.Count;

    private void OnTabChanged(int index) => _activeTabIndex = index;

    private Task RetryCurrentTabAsync() => _activeTabIndex switch
    {
        0 => LookupRateLimit(),
        1 => RetryQuotaTabAsync(),
        2 => LookupScheduled(),
        _ => Task.CompletedTask
    };

    private Task RetryQuotaTabAsync() =>
        _selectedUsage is not null ? LookupUsage() : LookupQuota();

    // ── Rate Limits ──────────────────────────────────────────────────────────

    private async Task LookupRateLimit()
    {
        if (string.IsNullOrWhiteSpace(_clientId) || string.IsNullOrWhiteSpace(_rlTopic))
            return;

        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetRateLimitAsync(_clientId.Trim(), _rlTopic.Trim()).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _selectedLimit = null;
                _error = result.ErrorMessage ?? "Failed to load rate limit";
                return;
            }

            _selectedLimit = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task OpenSetRateLimitDialog()
    {
        var parameters = new DialogParameters<SetRateLimitDialog>();
        if (!string.IsNullOrWhiteSpace(_clientId))
            parameters.Add(x => x.InitialClientId, _clientId.Trim());
        if (!string.IsNullOrWhiteSpace(_rlTopic))
            parameters.Add(x => x.InitialTopic, _rlTopic.Trim());

        var dialog = await DialogService.ShowAsync<SetRateLimitDialog>("Set Rate Limit", parameters,
            new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true }).ConfigureAwait(false);
        var result = await dialog.Result.ConfigureAwait(false);
        if (result is { Canceled: false } && !string.IsNullOrWhiteSpace(_clientId) && !string.IsNullOrWhiteSpace(_rlTopic))
            await LookupRateLimit().ConfigureAwait(false);
    }

    private async Task RemoveRateLimit()
    {
        if (string.IsNullOrWhiteSpace(_clientId) || string.IsNullOrWhiteSpace(_rlTopic))
            return;

        var clientId = _clientId.Trim();
        var topic = _rlTopic.Trim();
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Remove Rate Limit",
            $"Are you sure you want to remove the rate limit for client '{clientId}' on topic '{topic}'?",
            yesText: "Remove",
            cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed != true)
            return;

        var result = await AdminClient.RemoveRateLimitAsync(clientId, topic).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to remove rate limit";
            return;
        }

        _selectedLimit = null;
        Snackbar.Add("Rate limit removed.", Severity.Info);
    }

    // ── Quotas ───────────────────────────────────────────────────────────────

    private async Task LookupQuota()
    {
        if (string.IsNullOrWhiteSpace(_tenantId))
            return;

        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetTenantQuotaAsync(_tenantId.Trim()).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _selectedQuota = null;
                _error = result.ErrorMessage ?? "Failed to load tenant quota";
                return;
            }

            _selectedQuota = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task OpenSetQuotaDialog()
    {
        var parameters = new DialogParameters<SetTenantQuotaDialog>();
        if (!string.IsNullOrWhiteSpace(_tenantId))
            parameters.Add(x => x.InitialTenantId, _tenantId.Trim());

        var dialog = await DialogService.ShowAsync<SetTenantQuotaDialog>("Set Tenant Quota", parameters,
            new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true }).ConfigureAwait(false);
        var result = await dialog.Result.ConfigureAwait(false);
        if (result is { Canceled: false } && !string.IsNullOrWhiteSpace(_tenantId))
            await LookupQuota().ConfigureAwait(false);
    }

    private async Task LookupUsage()
    {
        if (string.IsNullOrWhiteSpace(_tenantId))
            return;

        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetTenantUsageAsync(_tenantId.Trim()).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _selectedUsage = null;
                _error = result.ErrorMessage ?? "Failed to load tenant usage";
                return;
            }

            _selectedUsage = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    // ── Scheduling ───────────────────────────────────────────────────────────

    private async Task LookupScheduled()
    {
        if (string.IsNullOrWhiteSpace(_schedTopic))
            return;

        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.ListScheduledMessagesAsync(_schedTopic.Trim()).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _scheduledMessages = [];
                _error = result.ErrorMessage ?? "Failed to load scheduled messages";
                return;
            }

            _scheduledMessages = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task CancelScheduled(string scheduleId)
    {
        if (string.IsNullOrWhiteSpace(scheduleId))
            return;

        var trimmedScheduleId = scheduleId.Trim();
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Cancel Scheduled Message",
            $"Are you sure you want to cancel scheduled message '{trimmedScheduleId}'?",
            yesText: "Cancel Message",
            cancelText: "Keep").ConfigureAwait(false);

        if (confirmed != true)
            return;

        var result = await AdminClient.CancelScheduledMessageAsync(trimmedScheduleId).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to cancel scheduled message";
            return;
        }

        Snackbar.Add("Scheduled message canceled.", Severity.Info);
        if (!string.IsNullOrWhiteSpace(_schedTopic))
            await LookupScheduled().ConfigureAwait(false);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static string FormatBytes(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
        < 1024 * 1024 * 1024 => $"{bytes / (1024.0 * 1024):F1} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):F2} GB"
    };

    private static string GetPct(TenantUsageDto u, string key) =>
        u.UsagePercentages.TryGetValue(key, out var pct) ? $"{pct:F1}%" : "–";
}
