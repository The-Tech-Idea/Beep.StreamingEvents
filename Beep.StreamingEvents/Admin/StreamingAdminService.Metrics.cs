using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    public async Task<OperationResult<IReadOnlyList<StreamMetricDto>>> GetCurrentMetricsAsync(
        CancellationToken ct = default)
    {
        try
        {
            var topicNames = _runtimeReadModel.AllTopics
                .Select(t => t.ResolvedTopicName)
                .ToList();

            IReadOnlyList<ConsumerGroupLagReport> lagReports = Array.Empty<ConsumerGroupLagReport>();
            if (_lagMonitor is not null)
            {
                try
                {
                    lagReports = await _lagMonitor.GetAllLagsAsync(ct).ConfigureAwait(false);
                }
                catch
                {
                    lagReports = Array.Empty<ConsumerGroupLagReport>();
                }
            }

            var lagByTopic = lagReports
                .SelectMany(r => r.Snapshots ?? Array.Empty<LagSnapshot>())
                .GroupBy(s => s.Topic, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => (double)g.Sum(s => s.Lag), StringComparer.Ordinal);

            var metrics = new List<StreamMetricDto>(topicNames.Count * 3);
            var now     = DateTimeOffset.UtcNow;

            foreach (var topic in topicNames)
            {
                var published = (double)_runtimeReadModel.ReadCounter(topic, "published");
                var consumed  = (double)_runtimeReadModel.ReadCounter(topic, "consumed");
                lagByTopic.TryGetValue(topic, out var lag);

                var labels = new Dictionary<string, string> { ["topic"] = topic };

                metrics.Add(new StreamMetricDto { Name = $"{topic}.published", Value = published, Unit = "messages", Labels = labels, Timestamp = now });
                metrics.Add(new StreamMetricDto { Name = $"{topic}.consumed",  Value = consumed,  Unit = "messages", Labels = labels, Timestamp = now });
                metrics.Add(new StreamMetricDto { Name = $"{topic}.lag",       Value = lag,       Unit = "messages", Labels = labels, Timestamp = now });

                // R3-P3-05 G-2: Surface all in-process counters, not just published/consumed/lag.
                foreach (var counterKey in new[] { "failed", "rejected", "dead-lettered",
                                                    "duplicate", "retried",
                                                    "circuit-breaker-tripped", "schema-validation-failed" })
                {
                    var v = (double)_runtimeReadModel.ReadCounter(topic, counterKey);
                    if (v > 0)
                    {
                        metrics.Add(new StreamMetricDto
                        {
                            Name = $"{topic}.{counterKey}",
                            Value = v,
                            Unit = counterKey == "circuit-breaker-tripped" ? "events" : "messages",
                            Labels = labels,
                            Timestamp = now
                        });
                    }
                }
            }

            return OperationResult<IReadOnlyList<StreamMetricDto>>.Ok(metrics);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to collect metrics");
            return OperationResult<IReadOnlyList<StreamMetricDto>>.Fail(
                $"Failed to retrieve metrics: {ex.Message}", 500);
        }
    }

    public Task<OperationResult<MetricSeriesDto>> GetMetricSeriesAsync(
        string metricName, CancellationToken ct = default)
    {
        try
        {
            var topicNames = _runtimeReadModel.AllTopics
                .Select(t => t.ResolvedTopicName)
                .ToList();

            var points = topicNames.Select(topic =>
            {
                var value = (double)_runtimeReadModel.ReadCounter(topic, metricName);
                return new MetricDataPointDto
                {
                    Timestamp = DateTimeOffset.UtcNow,
                    Value     = value,
                    Label     = topic,
                };
            }).ToList();

            return Task.FromResult(OperationResult<MetricSeriesDto>.Ok(new MetricSeriesDto
            {
                MetricName = metricName,
                Points     = points,
            }));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to collect metric series for {Metric}", metricName);
            return Task.FromResult(OperationResult<MetricSeriesDto>.Fail(
                $"Failed to retrieve metric series: {ex.Message}", 500));
        }
    }
}
