using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Manages alert rules, evaluates them against a <see cref="MetricsCollector"/>,
/// tracks fired-alert history, and dispatches notifications.
/// </summary>
public sealed class AlertManager : IAsyncDisposable, IAlertSink
{
    private readonly IMetricsCollector _metrics;
    private readonly ILogger<AlertManager>? _logger;
    private readonly List<AlertRuleDto> _rules = new();
    private readonly List<IAlertNotificationChannel> _channels = new();
    private readonly ConcurrentBag<AlertHistoryEntry> _history = new();
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _silencedUntil = new();

    private CancellationTokenSource _cts;
    private Task _evalLoop;
    private TimeSpan _evaluationInterval = TimeSpan.FromSeconds(30);

    public AlertManager(IMetricsCollector metrics, ILogger<AlertManager>? logger = null)
    {
        _metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
        _logger = logger;
    }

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
    public void AddChannel(IAlertNotificationChannel channel) => _channels.Add(channel ?? throw new ArgumentNullException(nameof(channel)));

    /// <summary>Return registered notification channels.</summary>
    public IReadOnlyList<IAlertNotificationChannel> GetChannels() => _channels.ToList().AsReadOnly();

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
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Alert evaluation loop failed; continuing after transient error");
            }
        }
    }

    private async Task NotifyChannelsAsync(AlertHistoryEntry alert, CancellationToken ct)
    {
        foreach (var ch in _channels)
        {
            try { await ch.NotifyAsync(alert, ct).ConfigureAwait(false); }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Alert notification channel {ChannelName} failed for rule {RuleId}",
                    ch.Name,
                    alert.RuleId);
            }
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
            {
                try { await _evalLoop.ConfigureAwait(false); }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Alert evaluation loop ended with an unexpected error during disposal");
                }
            }
            _cts.Dispose();
        }
        _lock.Dispose();
    }
}
