using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;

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

    private LagCalculatorService? _lagCalculator;

    public StreamingAdminConsumerService(
        IBrokerAdminClient             brokerAdminClient,
        ILogger<StreamingAdminService> logger)
    {
        ArgumentNullException.ThrowIfNull(brokerAdminClient);
        ArgumentNullException.ThrowIfNull(logger);

        _brokerAdminClient = brokerAdminClient;
        _logger            = logger;
    }

    public bool HasLagCalculator => _lagCalculator is not null;

    public void SetLagCalculator(LagCalculatorService service)
        => _lagCalculator = service ?? throw new ArgumentNullException(nameof(service));

    public async Task<OperationResult<PagedResult<ConsumerGroupSummaryDto>>> GetConsumerGroupsAsync(
        PaginationRequest pagination, CancellationToken ct = default)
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

            var dtos = groups.Select(g => new ConsumerGroupSummaryDto
            {
                GroupId     = g.GroupId,
                State       = g.State ?? "Unknown",
                MemberCount = g.MemberCount,
                TotalLag    = 0,
                Topics      = g.AssignedTopics?.ToArray() ?? [],
            }).ToList();

            var paged = dtos.Skip(pagination.Skip).Take(pagination.PageSize).ToList();
            return OperationResult<PagedResult<ConsumerGroupSummaryDto>>.Ok(
                PagedResult<ConsumerGroupSummaryDto>.From(paged, dtos.Count, pagination.Page, pagination.PageSize));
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
                Host           = string.Empty,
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

                    partitionLags.AddRange(topicOffsets.Select(o => new PartitionLagDto
                    {
                        Topic         = topic,
                        Partition     = o.Partition,
                        CurrentOffset = o.CommittedOffset,
                        EndOffset     = o.HighWatermark,
                        Lag           = o.Lag,
                    }));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex,
                        "Failed to load committed offsets for consumer group {GroupId} topic {Topic}; continuing with partial lag detail",
                        groupId,
                        topic);
                }
            }

            return OperationResult<ConsumerGroupDetailDto>.Ok(new ConsumerGroupDetailDto
            {
                GroupId       = info.GroupId,
                State         = info.State ?? "Unknown",
                MemberCount   = members.Count,
                TotalLag      = partitionLags.Sum(o => o.Lag),
                Topics        = allTopics,
                Members       = members,
                PartitionLags = partitionLags,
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
}
