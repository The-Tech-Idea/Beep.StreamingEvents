using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Config;
using TheTechIdea.Beep.StreamandEvents.Migration;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;
using TheTechIdea.Beep.StreamandEvents.Telemetry;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    // ── Optional Phase-12 dependencies (set after construction) ───────────
    private MetricHistoryStore     _metricHistory;
    private StreamLineageTracker   _lineageTracker;
    private Services.AlertManager  _alertManager;
    private IAlertAdministrationFacade _alertAdministrationFacade;
    private PlaygroundMode         _playground;
    private ConfigValidator        _configValidator;
    private IMigrationAssistant    _migrationAssistant;

    public void SetMetricHistoryStore(MetricHistoryStore store) => _metricHistory = store;
    public void SetLineageTracker(StreamLineageTracker tracker) => _lineageTracker = tracker;
    public void SetAlertManager(Services.AlertManager manager) => _alertManager = manager;
    public void SetAlertAdministrationFacade(IAlertAdministrationFacade facade) => _alertAdministrationFacade = facade;
    public void SetPlayground(PlaygroundMode playground) => _playground = playground;
    public void SetConfigValidator(ConfigValidator validator) => _configValidator = validator;
    public void SetMigrationAssistant(IMigrationAssistant assistant) => _migrationAssistant = assistant;

    // ═════════════════════════════════════════════════════════════════════
    //  Metric History
    // ═════════════════════════════════════════════════════════════════════

    // R3-P3-05 G-1: MetricHistoryStore requires an external bridge to populate it.
    // Hosts must call MetricHistoryStore.StartCollectionLoop() with a delegate that
    // snapshots all in-process counters from IStreamRuntimeReadModel.ReadCounter()
    // at a 60-second interval. Without this bridge, GetMetricHistoryAsync always
    // returns 501. See R3-P3-05 §6 G-1 for the recommended collector pattern.

    public async Task<OperationResult<MetricHistoryDto>> GetMetricHistoryAsync(
        MetricHistoryQueryDto query, CancellationToken ct = default)
    {
        try
        {
            if (_metricHistory == null)
                return OperationResult<MetricHistoryDto>.Fail("MetricHistoryStore not configured", 501);

            if (!Enum.TryParse<MetricResolution>(query.Resolution, true, out var resolution))
                resolution = MetricResolution.Raw;

            var points = await _metricHistory.QueryAsync(
                query.MetricName, query.From.UtcDateTime, query.To.UtcDateTime, resolution).ConfigureAwait(false);

            var dto = new MetricHistoryDto
            {
                MetricName = query.MetricName,
                Resolution = resolution.ToString(),
                Points = points.Select(p => new MetricDataPointDto
                {
                    Timestamp = p.Timestamp,
                    Value     = p.Value,
                    Label     = p.Label ?? string.Empty
                }).ToList()
            };
            return OperationResult<MetricHistoryDto>.Ok(dto);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to query metric history");
            return OperationResult<MetricHistoryDto>.Fail(ex.Message, 500);
        }
    }

    public Task<OperationResult<IReadOnlyList<string>>> GetAvailableMetricsAsync(CancellationToken ct = default)
    {
        if (_metricHistory == null)
            return Task.FromResult(OperationResult<IReadOnlyList<string>>.Fail("MetricHistoryStore not configured", 501));

        var names = _metricHistory.GetMetricNames();
        return Task.FromResult(OperationResult<IReadOnlyList<string>>.Ok(names));
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Lineage
    // ═════════════════════════════════════════════════════════════════════

    public async Task<OperationResult<LineageGraphDto>> GetLineageGraphAsync(CancellationToken ct = default)
    {
        try
        {
            if (_lineageTracker == null)
                return OperationResult<LineageGraphDto>.Fail("LineageTracker not configured", 501);

            var graph = await _lineageTracker.GetLineageGraphAsync(ct).ConfigureAwait(false);
            return OperationResult<LineageGraphDto>.Ok(MapGraph(graph));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get lineage graph");
            return OperationResult<LineageGraphDto>.Fail(ex.Message, 500);
        }
    }

    public async Task<OperationResult<LineageGraphDto>> GetTopicLineageAsync(string topicId, CancellationToken ct = default)
    {
        try
        {
            if (_lineageTracker == null)
                return OperationResult<LineageGraphDto>.Fail("LineageTracker not configured", 501);

            var graph = await _lineageTracker.GetTopicLineageAsync(topicId, ct).ConfigureAwait(false);
            return OperationResult<LineageGraphDto>.Ok(MapGraph(graph));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get topic lineage");
            return OperationResult<LineageGraphDto>.Fail(ex.Message, 500);
        }
    }

    public async Task<OperationResult<LineageMermaidDto>> GetLineageMermaidAsync(CancellationToken ct = default)
    {
        try
        {
            if (_lineageTracker == null)
                return OperationResult<LineageMermaidDto>.Fail("LineageTracker not configured", 501);

            var mermaid = await _lineageTracker.ExportMermaidAsync(ct).ConfigureAwait(false);
            return OperationResult<LineageMermaidDto>.Ok(new LineageMermaidDto { Mermaid = mermaid });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to export Mermaid lineage");
            return OperationResult<LineageMermaidDto>.Fail(ex.Message, 500);
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Alert History
    // ═════════════════════════════════════════════════════════════════════

    public Task<OperationResult<IReadOnlyList<AlertHistoryEntryDto>>> GetAlertHistoryAsync(CancellationToken ct = default)
    {
        if (_alertManager == null)
            return Task.FromResult(OperationResult<IReadOnlyList<AlertHistoryEntryDto>>.Fail("AlertManager not configured", 501));

        var history = _alertManager.GetHistory()
            .Select(h => new AlertHistoryEntryDto
            {
                RuleId      = h.RuleId,
                RuleName    = h.RuleName,
                Severity    = h.Severity,
                ActualValue = h.ActualValue,
                Threshold   = h.Threshold,
                FiredAt     = h.FiredAt,
                Detail      = h.Detail ?? string.Empty
            }).ToList();

        return Task.FromResult(OperationResult<IReadOnlyList<AlertHistoryEntryDto>>.Ok(
            (IReadOnlyList<AlertHistoryEntryDto>)history));
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Playground
    // ═════════════════════════════════════════════════════════════════════

    public async Task<OperationResult<PlaygroundStatusDto>> StartPlaygroundAsync(
        PlaygroundStartViewModel vm, CancellationToken ct = default)
    {
        try
        {
            _playground ??= new PlaygroundMode();
            await _playground.StartAsync(new PlaygroundOptions
            {
                DemoTopics         = vm.DemoTopics,
                SeedSampleData     = vm.SeedSampleData,
                SampleMessageCount = vm.SampleMessageCount,
                AutoShutdownAfter  = vm.AutoShutdownSeconds.HasValue
                    ? TimeSpan.FromSeconds(vm.AutoShutdownSeconds.Value)
                    : null
            }, ct).ConfigureAwait(false);

            return OperationResult<PlaygroundStatusDto>.Ok(new PlaygroundStatusDto
            {
                IsRunning  = true,
                InstanceId = "playground",
                DemoTopics = _playground.DemoTopics
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to start playground");
            return OperationResult<PlaygroundStatusDto>.Fail(ex.Message, 500);
        }
    }

    public async Task<OperationResult<bool>> StopPlaygroundAsync(CancellationToken ct = default)
    {
        try
        {
            if (_playground == null)
                return OperationResult<bool>.Fail("Playground not running", 404);

            await _playground.DisposeAsync().ConfigureAwait(false);
            _playground = null;
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to stop playground");
            return OperationResult<bool>.Fail(ex.Message, 500);
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Config Validation
    // ═════════════════════════════════════════════════════════════════════

    public Task<OperationResult<ConfigValidationResultDto>> ValidateConfigAsync(
        ConfigValidationRequestDto request, CancellationToken ct = default)
    {
        try
        {
            _configValidator ??= new ConfigValidator();
            BeepStreamingOptions options;
            try
            {
                options = JsonSerializer.Deserialize<BeepStreamingOptions>(request.ConfigJson);
            }
            catch (JsonException jex)
            {
                var errorResult = new ConfigValidationResultDto
                {
                    IsValid     = false,
                    Diagnostics = new[] { new ConfigDiagnosticDto { Severity = "Error", Field = "JSON", Message = jex.Message, SuggestedFix = "Fix JSON syntax." } }
                };
                return Task.FromResult(OperationResult<ConfigValidationResultDto>.Ok(errorResult));
            }

            var result = _configValidator.Validate(options);
            var dto = new ConfigValidationResultDto
            {
                IsValid     = result.IsValid,
                Diagnostics = result.Diagnostics.Select(d => new ConfigDiagnosticDto
                {
                    Severity     = d.Severity.ToString(),
                    Field        = d.Field,
                    Message      = d.Message,
                    SuggestedFix = d.SuggestedFix ?? string.Empty
                }).ToList()
            };
            return Task.FromResult(OperationResult<ConfigValidationResultDto>.Ok(dto));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to validate config");
            return Task.FromResult(OperationResult<ConfigValidationResultDto>.Fail(ex.Message, 500));
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Migration
    // ═════════════════════════════════════════════════════════════════════

    public async Task<OperationResult<MigrationAnalysisDto>> AnalyseMigrationSourceAsync(
        MigrationAnalyseViewModel vm, CancellationToken ct = default)
    {
        try
        {
            if (_migrationAssistant is null)
                return OperationResult<MigrationAnalysisDto>.Fail("Migration assistant not configured. Call SetMigrationAssistant() first.", 501);
            var config = new MigrationSourceConfig
            {
                BootstrapServers = vm.BootstrapServers,
                Properties       = vm.Properties ?? new()
            };
            var analysis = await _migrationAssistant.AnalyseAsync(config, ct).ConfigureAwait(false);
            return OperationResult<MigrationAnalysisDto>.Ok(new MigrationAnalysisDto
            {
                SourceBrokerType   = analysis.SourceBrokerType,
                AnalysedAt         = analysis.AnalysedAt,
                TopicCount         = analysis.Topics.Count,
                ConsumerGroupCount = analysis.ConsumerGroups.Count,
                EstimatedMessages  = analysis.EstimatedTotalMessages,
                Warnings           = analysis.Warnings.ToList()
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to analyse migration source");
            return OperationResult<MigrationAnalysisDto>.Fail(ex.Message, 500);
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static LineageGraphDto MapGraph(LineageGraph graph) => new()
    {
        Nodes = graph.Nodes.Select(n => new LineageNodeDto
        {
            Id       = n.Id,
            Name     = n.Name,
            Kind     = n.Kind.ToString(),
            Metadata = n.Metadata
        }).ToList(),
        Edges = graph.Edges.Select(e => new LineageEdgeDto
        {
            SourceId = e.SourceId,
            TargetId = e.TargetId,
            Label    = e.Label ?? string.Empty
        }).ToList()
    };
}
