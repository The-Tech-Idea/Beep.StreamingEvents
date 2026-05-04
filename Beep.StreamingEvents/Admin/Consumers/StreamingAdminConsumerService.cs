using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;
using System.Collections.Concurrent;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Consumers;

/// <summary>
/// Implementation of <see cref="IStreamingAdminConsumerService"/>.  Encapsulates
/// the optional <see cref="LagCalculatorService"/> and delegates broker-admin calls
/// through the shared <see cref="IBrokerAdminClient"/> that the root admin service
/// already holds.
/// </summary>
public sealed class StreamingAdminConsumerService : IStreamingAdminConsumerService
{
    private readonly IBrokerAdminClient            _brokerAdminClient;
    private readonly ILogger<StreamingAdminService> _logger;
    private readonly IStreamStorageProvider?         _storageProvider;
    private readonly ConcurrentDictionary<string, List<ConsumerGroupStateTransitionDto>> _stateHistory = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, object> _stateHistoryLocks = new(StringComparer.Ordinal);

    private LagCalculatorService? _lagCalculator;

    public StreamingAdminConsumerService(
        IBrokerAdminClient             brokerAdminClient,
        ILogger<StreamingAdminService> logger,
        IStreamStorageProvider?        storageProvider = null)
    {
        ArgumentNullException.ThrowIfNull(brokerAdminClient);
        ArgumentNullException.ThrowIfNull(logger);

        _brokerAdminClient = brokerAdminClient;
        _logger            = logger;
        _storageProvider   = storageProvider;
    }

    public bool HasLagCalculator => _lagCalculator is not null;

    public void SetLagCalculator(LagCalculatorService service)
        => _lagCalculator = service ?? throw new ArgumentNullException(nameof(service));

    public async Task<OperationResult<PagedResult<ConsumerGroupSummaryDto>>> GetConsumerGroupsAsync(
        PaginationRequest pagination, CancellationToken ct = default, string? search = null, string? stateFilter = null)
    {
        try
        {
            IReadOnlyList<ConsumerGroupSummary> groups;
            try
            {
                groups = await _brokerAdminClient.ListConsumerGroupsAsync(ct).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning(ex,
                    "Broker admin client unavailable; returning an empty consumer group page");

                return OperationResult<PagedResult<ConsumerGroupSummaryDto>>.Ok(
                    PagedResult<ConsumerGroupSummaryDto>.Empty(pagination.Page, pagination.PageSize));
            }

            var filtered = groups
                .Where(group => MatchesSearch(group, search) && MatchesStateFilter(group.State, stateFilter))
                .OrderBy(group => group.GroupId, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var pagedGroups = filtered.Skip(pagination.Skip).Take(pagination.PageSize).ToList();
            var paged = new List<ConsumerGroupSummaryDto>(pagedGroups.Count);
            foreach (var group in pagedGroups)
            {
                var totalLag = await TryGetTotalLagAsync(group.GroupId, ct).ConfigureAwait(false);
                ObserveState(group.GroupId, group.State, group.MemberCount, totalLag);

                paged.Add(new ConsumerGroupSummaryDto
                {
                    GroupId     = group.GroupId,
                    State       = group.State ?? "Unknown",
                    MemberCount = group.MemberCount,
                    TotalLag    = totalLag,
                    Topics      = group.AssignedTopics?.ToArray() ?? [],
                });
            }

            return OperationResult<PagedResult<ConsumerGroupSummaryDto>>.Ok(
                PagedResult<ConsumerGroupSummaryDto>.From(paged, filtered.Count, pagination.Page, pagination.PageSize));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list consumer groups");
            return OperationResult<PagedResult<ConsumerGroupSummaryDto>>.Fail(
                "Failed to retrieve consumer groups", 500);
        }
    }

    public async Task<OperationResult<ConsumerGroupDetailDto>> GetConsumerGroupDetailAsync(
        string groupId, CancellationToken ct = default)
    {
        try
        {
            var info = await _brokerAdminClient.DescribeConsumerGroupAsync(groupId, ct).ConfigureAwait(false);

            var members = info.Members.Select(m => new ConsumerMemberDto
            {
                MemberId       = m.MemberId,
                ClientId       = m.ClientId,
                Host           = m.ClientHost ?? string.Empty,
                AssignedTopics = m.PartitionAssignments.Select(p => p.Topic).Distinct().ToList(),
            }).ToList();

            var allTopics = info.Members
                .SelectMany(m => m.PartitionAssignments.Select(p => p.Topic))
                .Distinct()
                .ToList();

            var partitionLags = new List<PartitionLagDto>();
            foreach (var topic in allTopics)
            {
                try
                {
                    var topicOffsets = await _brokerAdminClient
                        .GetCommittedOffsetsAsync(groupId, topic, ct)
                        .ConfigureAwait(false);

                    foreach (var offset in topicOffsets)
                    {
                        partitionLags.Add(new PartitionLagDto
                        {
                            Topic         = topic,
                            Partition     = offset.Partition,
                            StartOffset   = await TryGetStartOffsetAsync(topic, offset.Partition, ct).ConfigureAwait(false),
                            CurrentOffset = offset.CommittedOffset,
                            EndOffset     = offset.HighWatermark,
                            Lag           = offset.Lag,
                        });
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex,
                        "Failed to load committed offsets for consumer group {GroupId} topic {Topic}; continuing with partial lag detail",
                        groupId,
                        topic);
                }
            }

            var orderedLags = partitionLags
                .OrderBy(lag => lag.Topic, StringComparer.OrdinalIgnoreCase)
                .ThenBy(lag => lag.Partition)
                .ToList();
            var totalLag = orderedLags.Sum(offset => offset.Lag);

            ObserveState(info.GroupId, info.State, members.Count, totalLag);

            return OperationResult<ConsumerGroupDetailDto>.Ok(new ConsumerGroupDetailDto
            {
                GroupId       = info.GroupId,
                State         = info.State ?? "Unknown",
                MemberCount   = members.Count,
                TotalLag      = totalLag,
                Topics        = allTopics,
                Members       = members,
                PartitionLags = orderedLags,
                StateHistory  = GetStateHistory(info.GroupId),
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to describe consumer group {GroupId}", groupId);
            return OperationResult<ConsumerGroupDetailDto>.Fail(
                $"Failed to retrieve consumer group '{groupId}': {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> ResetOffsetAsync(
        ResetOffsetViewModel vm, CancellationToken ct = default)
    {
        try
        {
            var target = Enum.TryParse<OffsetResetTarget>(vm.Target, ignoreCase: true, out var parsed)
                ? parsed
                : OffsetResetTarget.Earliest;

            var request = new ResetOffsetsRequest
            {
                ConsumerGroupId = vm.GroupId,
                Topic           = vm.Topic,
                Partitions      = Array.Empty<int>(),
                Target          = target,
                SpecificOffset  = vm.Offset,
                Timestamp       = vm.Timestamp,
            };

            await _brokerAdminClient.ResetOffsetsAsync(request, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex,
                "Broker admin client unavailable; cannot reset offsets for group {GroupId}",
                vm.GroupId);

            return OperationResult<bool>.Fail(
                "Broker admin client not configured; cannot reset consumer offsets", 501);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to reset offsets for group {GroupId}", vm.GroupId);
            return OperationResult<bool>.Fail($"Failed to reset offsets: {ex.Message}", 500);
        }
    }

    public Task<OperationResult<bool>> DeleteConsumerGroupAsync(
        string groupId, CancellationToken ct = default)
        => Task.FromResult(OperationResult<bool>.Fail(
            "Delete consumer group is not supported by the current broker client", 501));

    public async Task<OperationResult<ConsumerGroupLagDetailDto>> GetConsumerGroupLagDetailAsync(
        string groupId, CancellationToken ct = default)
    {
        if (_lagCalculator is null)
            return OperationResult<ConsumerGroupLagDetailDto>.Fail(
                "Lag calculator service is not configured", 501);

        try
        {
            var partitions = await _lagCalculator.ComputeAsync(groupId, ct).ConfigureAwait(false);
            var totalLag = 0L;
            var dtos = new List<PartitionLagDto>(partitions.Count);

            foreach (var p in partitions)
            {
                totalLag += p.Lag;
                dtos.Add(new PartitionLagDto
                {
                    Topic         = p.TopicName,
                    Partition     = p.Partition,
                    StartOffset   = await TryGetStartOffsetAsync(p.TopicName, p.Partition, ct).ConfigureAwait(false),
                    CurrentOffset = p.Committed,
                    EndOffset     = p.Hwm,
                    Lag           = p.Lag,
                });
            }

            return OperationResult<ConsumerGroupLagDetailDto>.Ok(
                new ConsumerGroupLagDetailDto(groupId, totalLag, dtos));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get lag detail for group {GroupId}", groupId);
            return OperationResult<ConsumerGroupLagDetailDto>.Fail(
                $"Failed to get consumer group lag detail: {ex.Message}", 500);
        }
    }

    private static bool MatchesSearch(ConsumerGroupSummary group, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
            return true;

        return group.GroupId.Contains(search, StringComparison.OrdinalIgnoreCase)
            || (group.State?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
            || (group.AssignedTopics?.Any(topic => topic.Contains(search, StringComparison.OrdinalIgnoreCase)) ?? false);
    }

    private static bool MatchesStateFilter(string? state, string? stateFilter)
    {
        if (string.IsNullOrWhiteSpace(stateFilter))
            return true;

        return string.Equals(NormalizeState(state), NormalizeState(stateFilter), StringComparison.OrdinalIgnoreCase)
            || (!string.IsNullOrWhiteSpace(state) && state.Contains(stateFilter, StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeState(string? state)
    {
        if (string.IsNullOrWhiteSpace(state))
            return "Unknown";

        if (state.Contains("rebalanc", StringComparison.OrdinalIgnoreCase))
            return "Rebalancing";

        return state;
    }

    private async Task<long> TryGetTotalLagAsync(string groupId, CancellationToken ct)
    {
        if (_lagCalculator is null)
            return 0;

        try
        {
            return await _lagCalculator.TotalLagAsync(groupId, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to compute total lag for consumer group {GroupId}; falling back to zero on the list page",
                groupId);
            return 0;
        }
    }

    private async Task<long> TryGetStartOffsetAsync(string topic, int partition, CancellationToken ct)
    {
        if (_storageProvider is null)
            return 0;

        try
        {
            return await _storageProvider.GetEarliestOffsetAsync(topic, partition, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to resolve earliest offset for {Topic}[{Partition}] while building consumer lag detail",
                topic,
                partition);
            return 0;
        }
    }

    private void ObserveState(string groupId, string? state, int memberCount, long totalLag)
    {
        var normalizedState = string.IsNullOrWhiteSpace(state) ? "Unknown" : state;
        var observedAt = DateTimeOffset.UtcNow;
        var stateLock = _stateHistoryLocks.GetOrAdd(groupId, static _ => new object());

        lock (stateLock)
        {
            var history = _stateHistory.GetOrAdd(groupId, static _ => []);
            var last = history.Count > 0 ? history[^1] : null;
            if (last is not null && string.Equals(last.State, normalizedState, StringComparison.OrdinalIgnoreCase))
                return;

            history.Add(new ConsumerGroupStateTransitionDto
            {
                State = normalizedState,
                ObservedAt = observedAt,
                MemberCount = memberCount,
                TotalLag = totalLag,
            });
        }
    }

    private IReadOnlyList<ConsumerGroupStateTransitionDto> GetStateHistory(string groupId)
    {
        if (!_stateHistory.TryGetValue(groupId, out var history) || history.Count == 0)
            return [];

        var stateLock = _stateHistoryLocks.GetOrAdd(groupId, static _ => new object());
        lock (stateLock)
        {
            return history.ToArray();
        }
    }
}
