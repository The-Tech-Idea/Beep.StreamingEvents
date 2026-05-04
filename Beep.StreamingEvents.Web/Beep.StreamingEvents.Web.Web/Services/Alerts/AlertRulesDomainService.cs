using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Alerts;

/// <summary>
/// Owns alert-rule state and all CRUD operations that the Overview dashboard needs.
/// Extracted from <c>Overview.razor.cs</c> to keep the page code-behind thin.
/// </summary>
public interface IAlertRulesDomainService
{
    bool IsLoading { get; }
    string? Error { get; }
    IReadOnlyList<AlertRuleDto> Rules { get; }
    IReadOnlyList<DashboardAlertPreset> Presets { get; }

    double GetThresholdDraft(string presetKey);
    void SetThresholdDraft(string presetKey, double value);
    bool IsPending(string presetKey);
    AlertRuleDto? FindRule(DashboardAlertPreset preset);

    Task LoadAsync(CancellationToken ct = default);
    Task CreateThresholdAsync(string presetKey, CancellationToken ct = default);
    Task ToggleMuteAsync(string ruleId, CancellationToken ct = default);
}

public sealed class AlertRulesDomainService : IAlertRulesDomainService
{
    private static readonly IReadOnlyList<DashboardAlertPreset> _presets =
    [
        new("consumer-lag",    "Consumer Lag",
            "Warn when lag remains elevated across consumer groups.",
            "Dashboard · Consumer Lag",    "consumer_lag",       1000, "PT5M", "Warning"),
        new("messages-in-rate","Messages In Rate",
            "Track sustained ingress spikes before they saturate partitions.",
            "Dashboard · Messages In Rate","messages_in_rate",   5000, "PT5M", "Warning"),
        new("error-rate",      "Error Rate",
            "Escalate when processing errors rise above the normal baseline.",
            "Dashboard · Error Rate",      "error_rate",            1, "PT1M", "Critical"),
    ];

    private readonly IStreamingAdminClient _adminClient;
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<string, double> _drafts;
    private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);

    private IReadOnlyList<AlertRuleDto> _rules = [];

    public bool IsLoading { get; private set; }
    public string? Error { get; private set; }
    public IReadOnlyList<AlertRuleDto> Rules => _rules;
    public IReadOnlyList<DashboardAlertPreset> Presets => _presets;

    public AlertRulesDomainService(IStreamingAdminClient adminClient)
    {
        _adminClient = adminClient;
        _drafts = _presets.ToDictionary(p => p.Key, p => p.DefaultThreshold, StringComparer.OrdinalIgnoreCase);
    }

    public double GetThresholdDraft(string presetKey)
        => _drafts.TryGetValue(presetKey, out var v) ? v : 0;

    public void SetThresholdDraft(string presetKey, double value)
        => _drafts[presetKey] = value;

    public bool IsPending(string presetKey)
        => _pending.Contains(presetKey);

    public AlertRuleDto? FindRule(DashboardAlertPreset preset)
        => _rules.FirstOrDefault(r => string.Equals(r.Name, preset.RuleName, StringComparison.OrdinalIgnoreCase))
           ?? _rules.FirstOrDefault(r => string.Equals(Normalize(r.Metric), Normalize(preset.Metric), StringComparison.Ordinal));

    public async Task LoadAsync(CancellationToken ct = default)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, ct);
        try
        {
            IsLoading = true;
            Error = null;

            var result = await _adminClient.GetAlertRulesAsync(linked.Token);
            if (result.IsSuccess && result.Value is not null)
            {
                _rules = result.Value;
                SyncDrafts();
            }
            else
            {
                Error = result.ErrorMessage ?? "Unable to load alert rules.";
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            IsLoading = false;
        }
    }

    public async Task CreateThresholdAsync(string presetKey, CancellationToken ct = default)
    {
        var preset = _presets.FirstOrDefault(p =>
            string.Equals(p.Key, presetKey, StringComparison.OrdinalIgnoreCase));
        if (preset is null || IsPending(presetKey)) return;

        if (FindRule(preset) is not null) return;  // rule already exists — caller should show info toast

        Error = null;
        _pending.Add(presetKey);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, ct);

        try
        {
            var result = await _adminClient.CreateAlertRuleAsync(
                new AlertRuleCreateViewModel
                {
                    Name = preset.RuleName,
                    Metric = preset.Metric,
                    Operator = "gt",
                    Threshold = GetThresholdDraft(presetKey),
                    Duration = preset.Duration,
                    Severity = preset.Severity,
                },
                linked.Token);

            if (result.IsSuccess && result.Value is not null)
            {
                _rules = [.. _rules, result.Value];
                SyncDrafts();
            }
            else
            {
                Error = result.ErrorMessage ?? $"Unable to create the {preset.Title} threshold.";
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _pending.Remove(presetKey);
        }
    }

    public async Task ToggleMuteAsync(string ruleId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ruleId)) return;

        Error = null;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, ct);

        try
        {
            var result = await _adminClient.ToggleAlertMuteAsync(ruleId, linked.Token);
            if (result.IsSuccess && result.Value is not null)
            {
                _rules =
                [
                    .. _rules.Select(r =>
                        string.Equals(r.RuleId, result.Value.RuleId, StringComparison.Ordinal)
                            ? result.Value : r)
                ];
            }
            else
            {
                Error = result.ErrorMessage ?? "Unable to update the alert rule.";
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void SyncDrafts()
    {
        foreach (var preset in _presets)
        {
            var existing = FindRule(preset);
            _drafts[preset.Key] = existing?.Threshold
                ?? _drafts.GetValueOrDefault(preset.Key, preset.DefaultThreshold);
        }
    }

    private static string Normalize(string? metric)
        => string.IsNullOrWhiteSpace(metric)
            ? string.Empty
            : metric.Replace('.', '_').Replace(' ', '_').Trim().ToLowerInvariant();
}

/// <summary>Immutable descriptor for a quick-create alert preset shown on the Overview dashboard.</summary>
public sealed record DashboardAlertPreset(
    string Key,
    string Title,
    string Description,
    string RuleName,
    string Metric,
    double DefaultThreshold,
    string Duration,
    string Severity);
