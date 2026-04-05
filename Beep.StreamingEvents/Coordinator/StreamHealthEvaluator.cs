using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents;

internal sealed class StreamHealthEvaluator
{
    public StreamHealthReport GetHealth(
        string topicName,
        string? consumerGroupId,
        bool isRunning,
        StreamSloProfile? sloProfile,
        Func<string, string, long> getCurrentLag,
        Func<string, string, double> getCurrentErrorRate,
        Func<string, string, double> getCurrentLatencyP99)
    {
        var issues = new List<string>();
        var status = StreamHealthStatus.Healthy;

        if (!isRunning)
        {
            issues.Add("Coordinator is not running.");
            return new StreamHealthReport
            {
                Topic = topicName,
                ConsumerGroup = consumerGroupId,
                Status = StreamHealthStatus.Unhealthy,
                Issues = issues
            };
        }

        if (sloProfile is not null && !string.IsNullOrWhiteSpace(consumerGroupId))
        {
            var lag = getCurrentLag(topicName, consumerGroupId);
            var errorRate = getCurrentErrorRate(topicName, consumerGroupId);
            var latencyP99 = getCurrentLatencyP99(topicName, consumerGroupId);

            if (lag > sloProfile.MaxLagMessages)
            {
                issues.Add($"Consumer lag {lag} exceeds SLO limit {sloProfile.MaxLagMessages}.");
                status = StreamHealthStatus.Degraded;
            }

            if (errorRate > sloProfile.MaxErrorRatePercent)
            {
                issues.Add($"Error rate {errorRate:F2}% exceeds SLO limit {sloProfile.MaxErrorRatePercent:F2}%.");
                status = StreamHealthStatus.Degraded;
            }

            if (latencyP99 > sloProfile.MaxHandlerLatencyP99Ms)
            {
                issues.Add($"Handler P99 latency {latencyP99:F0}ms exceeds SLO {sloProfile.MaxHandlerLatencyP99Ms:F0}ms.");
                status = StreamHealthStatus.Degraded;
            }
        }

        return new StreamHealthReport
        {
            Topic = topicName,
            ConsumerGroup = consumerGroupId,
            Status = status,
            Issues = issues
        };
    }

    public IReadOnlyList<StreamAlertRecord> EvaluateAlerts(
        IEnumerable<StreamSloProfile> sloProfiles,
        bool isRunning,
        Func<string, string, long> getCurrentLag,
        Func<string, string, double> getCurrentErrorRate,
        Func<string, string, double> getCurrentLatencyP99)
    {
        ArgumentNullException.ThrowIfNull(sloProfiles);

        var alerts = new List<StreamAlertRecord>();
        foreach (var sloProfile in sloProfiles)
        {
            var health = GetHealth(
                sloProfile.Topic,
                sloProfile.ConsumerGroup,
                isRunning,
                sloProfile,
                getCurrentLag,
                getCurrentErrorRate,
                getCurrentLatencyP99);

            if (health.Status == StreamHealthStatus.Degraded
                || health.Status == StreamHealthStatus.Unhealthy)
            {
                alerts.Add(new StreamAlertRecord
                {
                    Topic = sloProfile.Topic,
                    ConsumerGroup = sloProfile.ConsumerGroup,
                    SloProfileName = sloProfile.ProfileName,
                    Severity = health.Status == StreamHealthStatus.Unhealthy ? "Critical" : "Warning",
                    Reason = string.Join(" | ", health.Issues),
                    RemediationHint = "Check consumer lag, error logs, and broker connectivity."
                });
            }
        }

        return alerts;
    }
}