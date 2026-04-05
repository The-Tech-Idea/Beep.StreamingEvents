using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Services;

// ═══════════════════════════════════════════════════════════════════════════════
//  Alert Manager — evaluates alert rules against live metrics and dispatches
//  notifications via pluggable channels (webhook, log, custom delegate).
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>Result of a single alert evaluation cycle.</summary>
public sealed record AlertEvaluation(string RuleId, string RuleName, bool Fired, DateTimeOffset EvaluatedAt, double ActualValue, double Threshold);

/// <summary>History entry for a fired alert.</summary>
public sealed record AlertHistoryEntry(
    string RuleId, string RuleName, string Severity,
    double ActualValue, double Threshold,
    DateTimeOffset FiredAt, string Detail);

/// <summary>Pluggable notification channel.</summary>
public interface IAlertNotificationChannel
{
    string Name { get; }
    Task NotifyAsync(AlertHistoryEntry alert, CancellationToken ct = default);
}

/// <summary>Webhook notification channel — POSTs JSON to a URL.</summary>
public sealed class WebhookAlertChannel : IAlertNotificationChannel
{
    private readonly HttpClient _http;
    private readonly string _webhookUrl;

    public string Name => "Webhook";

    public WebhookAlertChannel(string webhookUrl, HttpClient httpClient = null)
    {
        _webhookUrl = webhookUrl ?? throw new ArgumentNullException(nameof(webhookUrl));
        _http       = httpClient ?? new HttpClient();
    }

    public async Task NotifyAsync(AlertHistoryEntry alert, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(alert);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        await _http.PostAsync(_webhookUrl, content, ct).ConfigureAwait(false);
    }
}

/// <summary>Delegate-based notification channel for custom integrations.</summary>
public sealed class DelegateAlertChannel : IAlertNotificationChannel
{
    private readonly Func<AlertHistoryEntry, CancellationToken, Task> _handler;
    public string Name { get; }

    public DelegateAlertChannel(string name, Func<AlertHistoryEntry, CancellationToken, Task> handler)
    {
        Name     = name ?? throw new ArgumentNullException(nameof(name));
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
    }

    public async Task NotifyAsync(AlertHistoryEntry alert, CancellationToken ct = default) =>
        await _handler(alert, ct).ConfigureAwait(false);
}

/// <summary>
/// Manages alert rules, evaluates them against a <see cref="MetricsCollector"/>,
/// tracks fired-alert history, and dispatches notifications.
/// </summary>
public sealed class AlertManager : IAsyncDisposable, IAlertSink
{
    private readonly IMetricsCollector _metrics;
    private readonly List<AlertRuleDto> _rules = new();
    private readonly List<IAlertNotificationChannel> _channels = new();
    private readonly ConcurrentBag<AlertHistoryEntry> _history = new();
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _silencedUntil = new();

    private CancellationTokenSource _cts;
    private Task _evalLoop;
    private TimeSpan _evaluationInterval = TimeSpan.FromSeconds(30);

    public AlertManager(IMetricsCollector metrics) =>
        _metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));

    // ═════════════════════════════════════════════════════════════════════
    //  Configuration
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>Add an alert rule.</summary>
    public async Task AddRuleAsync(AlertRuleDto rule, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try { _rules.Add(rule); }
        finally { _lock.Release(); }
    }

    /// <summary>Return all alert rules.</summary>
    public async Task<IReadOnlyList<AlertRuleDto>> GetRulesAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try { return _rules.ToList().AsReadOnly(); }
        finally { _lock.Release(); }
    }

    /// <summary>Toggle the mute state of a rule. Returns the updated rule, or null if not found.</summary>
    public async Task<AlertRuleDto?> ToggleMuteAsync(string ruleId, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var index = _rules.FindIndex(r => r.RuleId == ruleId);
            if (index < 0) return null;
            var toggled = _rules[index] with { IsMuted = !_rules[index].IsMuted };
            _rules[index] = toggled;
            return toggled;
        }
        finally { _lock.Release(); }
    }

    /// <summary>Remove an alert rule by ID.</summary>
    public async Task<bool> RemoveRuleAsync(string ruleId, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try { return _rules.RemoveAll(r => r.RuleId == ruleId) > 0; }
        finally { _lock.Release(); }
    }

    /// <summary>Register a notification channel.</summary>
    public void AddChannel(IAlertNotificationChannel channel) => _channels.Add(channel);

    /// <summary>Silence a rule for a duration.</summary>
    public void SilenceRule(string ruleId, TimeSpan duration) =>
        _silencedUntil[ruleId] = DateTimeOffset.UtcNow + duration;

    // ═════════════════════════════════════════════════════════════════════
    //  Evaluation
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>Start the background evaluation loop.</summary>
    public void Start(TimeSpan evaluationInterval)
    {
        _evaluationInterval = evaluationInterval;
        _cts     = new CancellationTokenSource();
        _evalLoop = RunEvalLoopAsync(_cts.Token);
    }

    /// <summary>Evaluate all rules once against the current metrics snapshot.</summary>
    public async Task<IReadOnlyList<AlertEvaluation>> EvaluateOnceAsync(CancellationToken ct = default)
    {
        var snapshot = await _metrics.CollectAsync(ct).ConfigureAwait(false);
        var metricValues = ExtractMetricValues(snapshot);
        var results = new List<AlertEvaluation>();

        await _lock.WaitAsync(ct).ConfigureAwait(false);
        List<AlertRuleDto> rulesCopy;
        try { rulesCopy = _rules.ToList(); }
        finally { _lock.Release(); }

        foreach (var rule in rulesCopy)
        {
            if (rule.IsMuted) continue;
            if (_silencedUntil.TryGetValue(rule.RuleId, out var until) && DateTimeOffset.UtcNow < until) continue;

            if (!metricValues.TryGetValue(rule.Metric, out var actual))
            {
                results.Add(new AlertEvaluation(rule.RuleId, rule.Name, false, DateTimeOffset.UtcNow, 0, rule.Threshold));
                continue;
            }

            var fired = rule.Operator switch
            {
                "gt" => actual > rule.Threshold,
                "lt" => actual < rule.Threshold,
                "eq" => Math.Abs(actual - rule.Threshold) < 0.001,
                "gte" => actual >= rule.Threshold,
                "lte" => actual <= rule.Threshold,
                _     => false
            };

            results.Add(new AlertEvaluation(rule.RuleId, rule.Name, fired, DateTimeOffset.UtcNow, actual, rule.Threshold));

            if (fired)
            {
                var entry = new AlertHistoryEntry(
                    rule.RuleId, rule.Name, rule.Severity,
                    actual, rule.Threshold, DateTimeOffset.UtcNow,
                    $"{rule.Metric} {rule.Operator} {rule.Threshold} (actual: {actual})");
                _history.Add(entry);
                await NotifyChannelsAsync(entry, ct).ConfigureAwait(false);
            }
        }
        return results;
    }

    /// <summary>Return the full alert history.</summary>
    public IReadOnlyList<AlertHistoryEntry> GetHistory() => _history.ToList();

    /// <summary>Return history for a specific rule.</summary>
    public IReadOnlyList<AlertHistoryEntry> GetHistoryForRule(string ruleId) =>
        _history.Where(h => h.RuleId == ruleId).ToList();

    // ═════════════════════════════════════════════════════════════════════
    //  IAlertSink — externally raised alerts
    // ═════════════════════════════════════════════════════════════════════

    /// <inheritdoc />
    public async Task RaiseAsync(string source, string severity, string message, double? metricValue = null, CancellationToken ct = default)
    {
        var entry = new AlertHistoryEntry(
            RuleId: $"external-{source}",
            RuleName: source,
            Severity: severity,
            ActualValue: metricValue ?? 0,
            Threshold: 0,
            FiredAt: DateTimeOffset.UtcNow,
            Detail: message);

        _history.Add(entry);
        await NotifyChannelsAsync(entry, ct).ConfigureAwait(false);
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Internals
    // ═════════════════════════════════════════════════════════════════════

    private async Task RunEvalLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(_evaluationInterval, ct).ConfigureAwait(false);
                await EvaluateOnceAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { break; }
            catch { /* swallow to keep loop alive */ }
        }
    }

    private async Task NotifyChannelsAsync(AlertHistoryEntry alert, CancellationToken ct)
    {
        foreach (var ch in _channels)
        {
            try { await ch.NotifyAsync(alert, ct).ConfigureAwait(false); }
            catch { /* swallow individual channel failures */ }
        }
    }

    private static Dictionary<string, double> ExtractMetricValues(MetricsSnapshot snapshot)
    {
        return new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            ["messages.in"]          = snapshot.TotalMessagesIn,
            ["messages.out"]         = snapshot.TotalMessagesOut,
            ["pending.messages"]     = snapshot.PendingMessages,
            ["stored.bytes"]         = snapshot.StoredBytes,
            ["topic.count"]          = snapshot.TopicCount,
            ["consumer.groups"]      = snapshot.ActiveConsumerGroups,
            ["total.nodes"]          = snapshot.TotalNodes,
            ["healthy.nodes"]        = snapshot.HealthyNodes,
            ["faulted.nodes"]        = snapshot.FaultedNodes,
            ["outbox.pending"]       = snapshot.OutboxPending,
            ["dlq.total"]            = snapshot.DlqTotal,
            ["uptime.seconds"]       = snapshot.Uptime.TotalSeconds,
        };
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is not null)
        {
            _cts.Cancel();
            if (_evalLoop is not null)
                try { await _evalLoop.ConfigureAwait(false); } catch { /* swallow */ }
            _cts.Dispose();
        }
        _lock.Dispose();
    }
}
