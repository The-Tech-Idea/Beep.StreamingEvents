using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

public sealed class AlertAdministrationFacade : IAlertAdministrationFacade
{
    private readonly AlertManager _alertManager;
    private readonly HttpClient _http;

    public AlertAdministrationFacade(AlertManager alertManager, HttpClient httpClient)
    {
        _alertManager = alertManager ?? throw new ArgumentNullException(nameof(alertManager));
        _http         = httpClient   ?? throw new ArgumentNullException(nameof(httpClient));
    }

    public async Task<OperatorActionResult<IReadOnlyList<AlertRuleDto>>> GetRulesAsync(
        CancellationToken ct = default)
    {
        try
        {
            var rules = await _alertManager.GetRulesAsync(ct).ConfigureAwait(false);
            return OperatorActionResult<IReadOnlyList<AlertRuleDto>>.Success(
                rules,
                $"Loaded {rules.Count} alert rule(s).",
                warnings: Array.Empty<string>());
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<IReadOnlyList<AlertRuleDto>>.Cancelled("Alert rule lookup was cancelled.");
        }
        catch (Exception ex)
        {
            return OperatorActionResult<IReadOnlyList<AlertRuleDto>>.Unexpected(
                "Failed to load alert rules.",
                ex.Message);
        }
    }

    public async Task<OperatorActionResult<AlertRuleDto>> CreateRuleAsync(
        CreateAlertRuleRequest request,
        CancellationToken ct = default)
    {
        var validationIssues = ValidateCreateRuleRequest(request, out var normalizedOperator, out var normalizedSeverity, out var duration);
        if (validationIssues.Count > 0)
        {
            return OperatorActionResult<AlertRuleDto>.ValidationFailed(
                "Alert rule request is invalid.",
                validationIssues.ToArray());
        }

        var rule = new AlertRuleDto
        {
            RuleId = Guid.NewGuid().ToString("N")[..8],
            Name = request.Name.Trim(),
            Metric = request.Metric.Trim(),
            Operator = normalizedOperator,
            Threshold = request.Threshold,
            Duration = XmlConvert.ToString(duration),
            Severity = normalizedSeverity,
            IsMuted = false,
            LastFired = null,
        };

        try
        {
            await _alertManager.AddRuleAsync(rule, ct).ConfigureAwait(false);
            return OperatorActionResult<AlertRuleDto>.Success(
                rule,
                $"Created alert rule '{rule.Name}'.",
                warnings: Array.Empty<string>());
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<AlertRuleDto>.Cancelled("Alert rule creation was cancelled.");
        }
        catch (ArgumentException ex)
        {
            return OperatorActionResult<AlertRuleDto>.ValidationFailed(
                "Alert rule request is invalid.",
                new OperatorValidationIssue("request", ex.Message));
        }
        catch (Exception ex)
        {
            return OperatorActionResult<AlertRuleDto>.Unexpected(
                "Failed to create alert rule.",
                ex.Message);
        }
    }

    public async Task<OperatorActionResult<AlertRuleDto>> ToggleMuteAsync(
        string ruleId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ruleId))
        {
            return OperatorActionResult<AlertRuleDto>.ValidationFailed(
                "Alert rule request is invalid.",
                new OperatorValidationIssue(nameof(ruleId), "Rule id is required."));
        }

        try
        {
            var toggled = await _alertManager.ToggleMuteAsync(ruleId.Trim(), ct).ConfigureAwait(false);
            if (toggled == null)
            {
                return OperatorActionResult<AlertRuleDto>.NotFound(
                    $"Alert rule '{ruleId.Trim()}' was not found.");
            }

            return OperatorActionResult<AlertRuleDto>.Success(
                toggled,
                $"Alert rule '{toggled.Name}' is now {(toggled.IsMuted ? "muted" : "active") }.",
                warnings: Array.Empty<string>());
        }
        catch (OperationCanceledException)
        {
            return OperatorActionResult<AlertRuleDto>.Cancelled("Alert rule update was cancelled.");
        }
        catch (Exception ex)
        {
            return OperatorActionResult<AlertRuleDto>.Unexpected(
                "Failed to update alert rule.",
                ex.Message);
        }
    }

    public Task<OperatorActionResult<IReadOnlyList<AlertChannelInfo>>> GetChannelsAsync(
        CancellationToken ct = default)
    {
        if (ct.IsCancellationRequested)
        {
            return Task.FromResult(
                OperatorActionResult<IReadOnlyList<AlertChannelInfo>>.Cancelled("Alert channel lookup was cancelled."));
        }

        try
        {
            var channels = _alertManager.GetChannels()
                .Select(channel => new AlertChannelInfo(channel.Name, GetChannelType(channel)))
                .ToList()
                .AsReadOnly();

            return Task.FromResult(
                OperatorActionResult<IReadOnlyList<AlertChannelInfo>>.Success(
                    channels,
                    $"Loaded {channels.Count} alert channel(s).",
                    warnings: Array.Empty<string>()));
        }
        catch (Exception ex)
        {
            return Task.FromResult(
                OperatorActionResult<IReadOnlyList<AlertChannelInfo>>.Unexpected(
                    "Failed to load alert channels.",
                    ex.Message));
        }
    }

    public Task<OperatorActionResult<AlertChannelInfo>> RegisterWebhookChannelAsync(
        RegisterWebhookAlertChannelRequest request,
        CancellationToken ct = default)
    {
        var validationIssues = ValidateWebhookChannelRequest(request, out var webhookUri);
        if (validationIssues.Count > 0)
        {
            return Task.FromResult(
                OperatorActionResult<AlertChannelInfo>.ValidationFailed(
                    "Alert channel request is invalid.",
                    validationIssues.ToArray()));
        }

        if (ct.IsCancellationRequested)
        {
            return Task.FromResult(
                OperatorActionResult<AlertChannelInfo>.Cancelled("Alert channel registration was cancelled."));
        }

        var channelName = request.Name.Trim();
        var existingNames = _alertManager.GetChannels().Select(channel => channel.Name);
        if (existingNames.Contains(channelName, StringComparer.OrdinalIgnoreCase))
        {
            return Task.FromResult(
                OperatorActionResult<AlertChannelInfo>.Conflict(
                    $"Alert channel '{channelName}' already exists."));
        }

        try
        {
            _alertManager.AddChannel(new WebhookAlertChannel(webhookUri.AbsoluteUri, _http, name: channelName));

            return Task.FromResult(
                OperatorActionResult<AlertChannelInfo>.Success(
                    new AlertChannelInfo(channelName, "Webhook"),
                    $"Registered webhook channel '{channelName}'.",
                    warnings: Array.Empty<string>()));
        }
        catch (ArgumentException ex)
        {
            return Task.FromResult(
                OperatorActionResult<AlertChannelInfo>.ValidationFailed(
                    "Alert channel request is invalid.",
                    new OperatorValidationIssue("request", ex.Message)));
        }
        catch (Exception ex)
        {
            return Task.FromResult(
                OperatorActionResult<AlertChannelInfo>.Unexpected(
                    "Failed to register alert channel.",
                    ex.Message));
        }
    }

    private static List<OperatorValidationIssue> ValidateCreateRuleRequest(
        CreateAlertRuleRequest request,
        out string normalizedOperator,
        out string normalizedSeverity,
        out TimeSpan duration)
    {
        var validationIssues = new List<OperatorValidationIssue>();

        normalizedOperator = string.Empty;
        normalizedSeverity = string.Empty;
        duration = TimeSpan.Zero;

        if (string.IsNullOrWhiteSpace(request.Name))
            validationIssues.Add(new OperatorValidationIssue(nameof(request.Name), "Rule name is required."));

        if (string.IsNullOrWhiteSpace(request.Metric))
            validationIssues.Add(new OperatorValidationIssue(nameof(request.Metric), "Metric name is required."));

        if (double.IsNaN(request.Threshold) || double.IsInfinity(request.Threshold))
        {
            validationIssues.Add(new OperatorValidationIssue(
                nameof(request.Threshold),
                "Threshold must be a finite number."));
        }

        if (!TryNormalizeOperator(request.Operator, out normalizedOperator))
        {
            validationIssues.Add(new OperatorValidationIssue(
                nameof(request.Operator),
                "Operator must be one of gt, gte, lt, lte, eq or a common symbolic equivalent."));
        }

        if (!TryNormalizeSeverity(request.Severity, out normalizedSeverity))
        {
            validationIssues.Add(new OperatorValidationIssue(
                nameof(request.Severity),
                "Severity must be Info, Warning, or Critical."));
        }

        if (!TryParseDuration(request.Duration, out duration))
        {
            validationIssues.Add(new OperatorValidationIssue(
                nameof(request.Duration),
                "Duration must be a valid ISO-8601 time span such as PT5M."));
        }
        else if (duration <= TimeSpan.Zero)
        {
            validationIssues.Add(new OperatorValidationIssue(
                nameof(request.Duration),
                "Duration must be greater than zero."));
        }

        return validationIssues;
    }

    private static List<OperatorValidationIssue> ValidateWebhookChannelRequest(
        RegisterWebhookAlertChannelRequest request,
        out Uri webhookUri)
    {
        var validationIssues = new List<OperatorValidationIssue>();
        webhookUri = null!;

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            validationIssues.Add(new OperatorValidationIssue(nameof(request.Name), "Channel name is required."));
        }

        if (string.IsNullOrWhiteSpace(request.WebhookUrl))
        {
            validationIssues.Add(new OperatorValidationIssue(nameof(request.WebhookUrl), "Webhook URL is required."));
            return validationIssues;
        }

        if (!Uri.TryCreate(request.WebhookUrl.Trim(), UriKind.Absolute, out webhookUri)
            || (webhookUri.Scheme != Uri.UriSchemeHttp && webhookUri.Scheme != Uri.UriSchemeHttps))
        {
            validationIssues.Add(new OperatorValidationIssue(
                nameof(request.WebhookUrl),
                "Webhook URL must be an absolute HTTP or HTTPS address."));
        }

        return validationIssues;
    }

    private static bool TryParseDuration(string durationText, out TimeSpan duration)
    {
        try
        {
            duration = XmlConvert.ToTimeSpan(durationText.Trim());
            return true;
        }
        catch (Exception)
        {
            duration = TimeSpan.Zero;
            return false;
        }
    }

    private static bool TryNormalizeOperator(string operatorText, out string normalizedOperator)
    {
        normalizedOperator = operatorText?.Trim().ToLowerInvariant() switch
        {
            ">" or "gt" or "greaterthan" or "greater-than" => "gt",
            ">=" or "gte" or "greaterthanorequal" or "greater-than-or-equal" => "gte",
            "<" or "lt" or "lessthan" or "less-than" => "lt",
            "<=" or "lte" or "lessthanorequal" or "less-than-or-equal" => "lte",
            "=" or "==" or "eq" or "equals" => "eq",
            _ => string.Empty,
        };

        return normalizedOperator.Length > 0;
    }

    private static bool TryNormalizeSeverity(string severityText, out string normalizedSeverity)
    {
        normalizedSeverity = severityText?.Trim().ToLowerInvariant() switch
        {
            "info" or "information" => "Info",
            "warning" or "warn" => "Warning",
            "critical" or "crit" => "Critical",
            _ => string.Empty,
        };

        return normalizedSeverity.Length > 0;
    }

    private static string GetChannelType(IAlertNotificationChannel channel)
        => channel switch
        {
            WebhookAlertChannel => "Webhook",
            DelegateAlertChannel => "Delegate",
            _ => channel.GetType().Name,
        };
}