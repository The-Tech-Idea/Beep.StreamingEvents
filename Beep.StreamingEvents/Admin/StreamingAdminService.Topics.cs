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
    public async Task<OperationResult<PagedResult<TopicSummaryDto>>> GetTopicsAsync(
        PaginationRequest pagination, string? search = null, CancellationToken ct = default)
    {
        try
        {
            IEnumerable<TopicSummaryDto> dtos;
            try
            {
                var providerTopics = await _storageProvider.ListTopicsAsync(ct).ConfigureAwait(false);
                IEnumerable<string> query = providerTopics;
                if (!string.IsNullOrWhiteSpace(search))
                    query = query.Where(t => t.Contains(search, StringComparison.OrdinalIgnoreCase));

                dtos = query.Select(t => new TopicSummaryDto
                {
                    Name              = t,
                    PartitionCount    = 0,
                    ReplicationFactor = 0,
                    MessageCount      = 0,
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Failed to list topics from storage; falling back to runtime read model (search={Search})",
                    search);

                var inMemoryTopics = _runtimeReadModel.AllTopics.AsEnumerable();
                if (!string.IsNullOrWhiteSpace(search))
                    inMemoryTopics = inMemoryTopics.Where(t =>
                        t.ResolvedTopicName.Contains(search, StringComparison.OrdinalIgnoreCase));

                dtos = inMemoryTopics.Select(t => new TopicSummaryDto
                {
                    Name              = t.ResolvedTopicName,
                    PartitionCount    = t.PartitionCount,
                    ReplicationFactor = t.ReplicationFactor,
                    MessageCount      = 0,
                });
            }

            var all   = dtos.ToList();
            var paged = all.Skip(pagination.Skip).Take(pagination.PageSize).ToList();
            return OperationResult<PagedResult<TopicSummaryDto>>.Ok(
                PagedResult<TopicSummaryDto>.From(paged, all.Count, pagination.Page, pagination.PageSize));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list topics");
            return OperationResult<PagedResult<TopicSummaryDto>>.Fail("Failed to retrieve topics", 500);
        }
    }

    public async Task<OperationResult<TopicDetailDto>> GetTopicDetailAsync(string name, CancellationToken ct = default)
    {
        try
        {
            var tpi = await _brokerAdminClient.DescribeTopicAsync(name, ct).ConfigureAwait(false);
            var partitions = tpi.Partitions.Select(p => new PartitionInfoDto
            {
                PartitionId      = p.Partition,
                LeaderNodeId     = p.Leader.ToString(),
                ReplicaNodeIds   = p.Replicas.Select(r => r.ToString()).ToList(),
                InSyncReplicaIds = p.Isr.Select(r => r.ToString()).ToList(),
                StartOffset      = 0,
                EndOffset        = 0,
            }).ToList();

            // Try to fetch storage-level retention config
            RetentionPolicyDto? retentionDto = null;
            try
            {
                var meta = await _storageProvider.GetTopicMetadataAsync(name, ct).ConfigureAwait(false);
                if (meta?.Config is { } cfg)
                {
                    retentionDto = new RetentionPolicyDto
                    {
                        MaxAgeMs        = cfg.RetentionPeriod.HasValue ? (long)cfg.RetentionPeriod.Value.TotalMilliseconds : null,
                        MaxSizeBytes    = cfg.MaxSizeBytes,
                        MaxMessageCount = cfg.MaxMessageCount,
                        CleanupMode     = cfg.CleanupMode.ToString(),
                    };
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Failed to load storage metadata for topic {Topic}; continuing without retention details",
                    name);
            }

            return OperationResult<TopicDetailDto>.Ok(new TopicDetailDto
            {
                Name              = name,
                PartitionCount    = tpi.Partitions.Count,
                ReplicationFactor = tpi.ReplicationFactor,
                MessageCount      = 0,
                RetentionPolicy   = retentionDto,
                Partitions        = partitions,
                Config            = new Dictionary<string, string>(tpi.Configs),
            });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex,
                "Broker admin client unavailable for topic {Topic}; falling back to runtime read model",
                name);

            var td = _runtimeReadModel.AllTopics.FirstOrDefault(t => t.ResolvedTopicName == name);
            if (td is null)
                return OperationResult<TopicDetailDto>.NotFound($"Topic '{name}' not found");

            return OperationResult<TopicDetailDto>.Ok(new TopicDetailDto
            {
                Name              = name,
                PartitionCount    = td.PartitionCount,
                ReplicationFactor = td.ReplicationFactor,
                MessageCount      = 0,
                RetentionPolicy   = null,
                Partitions        = [],
                Config            = new Dictionary<string, string>(),
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to describe topic {Topic}", name);
            return OperationResult<TopicDetailDto>.Fail($"Failed to describe topic '{name}'", 500);
        }
    }

    public async Task<OperationResult<TopicSummaryDto>> CreateTopicAsync(
        TopicCreateViewModel vm, CancellationToken ct = default)
    {
        try
        {
            var defaults = await ResolveTopicCreateDefaultsAsync(ct).ConfigureAwait(false);
            var effectivePartitionCount = vm.PartitionCount.GetValueOrDefault() > 0
                ? vm.PartitionCount.Value
                : defaults.PartitionCount;
            var effectiveReplicationFactor = vm.ReplicationFactor.GetValueOrDefault() > 0
                ? vm.ReplicationFactor.Value
                : defaults.ReplicationFactor;
            var effectiveIsCompacted = vm.IsCompacted ?? defaults.IsCompacted;

            var config = new TopicStorageConfig
            {
                RetentionPeriod = ResolveRequestedTopicRetentionPeriod(vm.RetentionMs, defaults.RetentionPeriod),
                MaxSizeBytes = vm.MaxSizeBytes ?? defaults.MaxSizeBytes,
                MaxMessageCount = vm.MaxMessageCount,
                IsCompacted = effectiveIsCompacted,
                ReplicationFactor = effectiveReplicationFactor,
                CleanupMode = effectiveIsCompacted ? RetentionCleanupMode.Compact : RetentionCleanupMode.Delete,
            };
            await _storageProvider.CreateTopicAsync(vm.TopicName, effectivePartitionCount, config, ct)
                .ConfigureAwait(false);

            return OperationResult<TopicSummaryDto>.Ok(new TopicSummaryDto
            {
                Name              = vm.TopicName,
                PartitionCount    = effectivePartitionCount,
                ReplicationFactor = effectiveReplicationFactor,
                MessageCount      = 0,
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create topic {Topic}", vm.TopicName);
            return OperationResult<TopicSummaryDto>.Fail($"Failed to create topic: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> DeleteTopicAsync(string name, CancellationToken ct = default)
    {
        try
        {
            await _storageProvider.DeleteTopicAsync(name, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete topic {Topic}", name);
            return OperationResult<bool>.Fail($"Failed to delete topic: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> UpdateTopicConfigAsync(
        string name, Dictionary<string, string> config, CancellationToken ct = default)
    {
        try
        {
            var request = new AlterTopicConfigRequest { TopicName = name, Configs = config };
            await _brokerAdminClient.AlterTopicConfigAsync(request, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (InvalidOperationException)
        {
            return OperationResult<bool>.Fail(
                "Broker admin client not configured; cannot alter topic config", 501);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update config for topic {Topic}", name);
            return OperationResult<bool>.Fail($"Failed to update topic config: {ex.Message}", 500);
        }
    }

    private async Task<TopicCreateDefaults> ResolveTopicCreateDefaultsAsync(CancellationToken ct)
    {
        var defaults = TopicCreateDefaults.Default;
        var selectionResult = await ResolveClusterConfigSelectionAsync(preferredSourceNodeId: null, ct).ConfigureAwait(false);
        if (!selectionResult.IsSuccess || selectionResult.Value is null)
            return defaults;

        var sourceConfig = selectionResult.Value.SourceConfig;
        var clusterReplicationFactor = sourceConfig.GetInt(
            "cluster.replication.factor",
            sourceConfig.GetInt("replication.factor", defaults.ReplicationFactor));

        return defaults with
        {
            PartitionCount = GetDefaultPartitionCount(sourceConfig),
            ReplicationFactor = GetDefaultTopicReplicationFactor(sourceConfig, clusterReplicationFactor),
            RetentionPeriod = GetDefaultTopicRetentionPeriod(sourceConfig),
            IsCompacted = GetDefaultTopicIsCompacted(sourceConfig),
            MaxSizeBytes = sourceConfig.ContainsKey("node.topic.max.size.bytes")
                ? sourceConfig.GetLong("node.topic.max.size.bytes")
                : defaults.MaxSizeBytes,
        };
    }

    private static TimeSpan? ResolveRequestedTopicRetentionPeriod(long? retentionMs, TimeSpan? defaultRetentionPeriod)
    {
        if (!retentionMs.HasValue)
            return defaultRetentionPeriod;

        return retentionMs.Value <= 0
            ? null
            : TimeSpan.FromMilliseconds(retentionMs.Value);
    }

    private sealed record TopicCreateDefaults(
        int PartitionCount,
        int ReplicationFactor,
        TimeSpan? RetentionPeriod,
        bool IsCompacted,
        long? MaxSizeBytes)
    {
        public static TopicCreateDefaults Default { get; } = new(
            PartitionCount: 4,
            ReplicationFactor: TopicStorageConfig.Default.ReplicationFactor,
            RetentionPeriod: TopicStorageConfig.Default.RetentionPeriod,
            IsCompacted: TopicStorageConfig.Default.IsCompacted,
            MaxSizeBytes: TopicStorageConfig.Default.MaxSizeBytes);
    }

    // ─── Retention ──────────────────────────────────────────────────────────

    public async Task<OperationResult<RetentionPolicyDto>> GetTopicRetentionAsync(
        string topicName, CancellationToken ct = default)
    {
        try
        {
            var meta = await _storageProvider.GetTopicMetadataAsync(topicName, ct).ConfigureAwait(false);
            if (meta is null)
                return OperationResult<RetentionPolicyDto>.NotFound($"Topic '{topicName}' not found");

            var cfg = meta.Config ?? TopicStorageConfig.Default;
            var dto = new RetentionPolicyDto
            {
                MaxAgeMs        = cfg.RetentionPeriod.HasValue ? (long)cfg.RetentionPeriod.Value.TotalMilliseconds : null,
                MaxSizeBytes    = cfg.MaxSizeBytes,
                MaxMessageCount = cfg.MaxMessageCount,
                CleanupMode     = cfg.CleanupMode.ToString(),
            };
            return OperationResult<RetentionPolicyDto>.Ok(dto);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get retention for topic {Topic}", topicName);
            return OperationResult<RetentionPolicyDto>.Fail($"Failed to get retention policy: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> SetTopicRetentionAsync(
        string topicName, RetentionPolicyDto policy, CancellationToken ct = default)
    {
        try
        {
            var meta = await _storageProvider.GetTopicMetadataAsync(topicName, ct).ConfigureAwait(false);
            if (meta is null)
                return OperationResult<bool>.NotFound($"Topic '{topicName}' not found");

            var existing = meta.Config ?? TopicStorageConfig.Default;
            var updated = new TopicStorageConfig
            {
                RetentionPeriod  = policy.MaxAgeMs.HasValue ? TimeSpan.FromMilliseconds(policy.MaxAgeMs.Value) : existing.RetentionPeriod,
                MaxSizeBytes     = policy.MaxSizeBytes ?? existing.MaxSizeBytes,
                MaxMessageCount  = policy.MaxMessageCount ?? existing.MaxMessageCount,
                IsCompacted      = existing.IsCompacted,
                ReplicationFactor = existing.ReplicationFactor,
                CleanupMode      = Enum.TryParse<RetentionCleanupMode>(policy.CleanupMode, true, out var mode) ? mode : existing.CleanupMode,
            };

            // Recreate topic with updated config (storage providers treat CreateTopic as upsert for config)
            await _storageProvider.CreateTopicAsync(topicName, meta.PartitionCount, updated, ct)
                .ConfigureAwait(false);

            _logger.LogInformation("Retention policy updated for topic {Topic}", topicName);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to set retention for topic {Topic}", topicName);
            return OperationResult<bool>.Fail($"Failed to set retention policy: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> TriggerRetentionAsync(
        string topicName, CancellationToken ct = default)
    {
        try
        {
            await _storageProvider.ApplyRetentionAsync(topicName, ct).ConfigureAwait(false);
            _logger.LogInformation("Manual retention triggered for topic {Topic}", topicName);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to trigger retention for topic {Topic}", topicName);
            return OperationResult<bool>.Fail($"Failed to trigger retention: {ex.Message}", 500);
        }
    }
}
