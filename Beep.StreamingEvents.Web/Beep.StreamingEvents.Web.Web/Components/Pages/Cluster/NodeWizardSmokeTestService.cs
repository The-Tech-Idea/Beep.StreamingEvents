using System.Text.Json;
using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

internal sealed record NodeWizardSmokeTestResult(
    NodeWizardValidationSeverity Severity,
    string Message,
    string TopicName,
    string MessageKey,
    bool CleanupSucceeded)
{
    public bool IsSuccess => Severity != NodeWizardValidationSeverity.Error;
}

internal interface INodeWizardSmokeTestClient
{
    Task<OperationResult<TopicDetailDto>> CreateTopicAsync(TopicCreateViewModel vm, CancellationToken ct = default);
    Task<OperationResult<TopicDetailDto>> GetTopicDetailAsync(string topicName, CancellationToken ct = default);
    Task<OperationResult<bool>> ProduceMessageAsync(ProduceMessageViewModel vm, CancellationToken ct = default);
    Task<OperationResult<PagedResult<MessageDto>>> GetMessagesAsync(string topicName, MessageFilterViewModel filter, CancellationToken ct = default);
    Task<OperationResult<bool>> DeleteTopicAsync(string topicName, CancellationToken ct = default);
}

internal sealed class NodeWizardSmokeTestAdminClient(IStreamingAdminClient adminClient) : INodeWizardSmokeTestClient
{
    public Task<OperationResult<TopicDetailDto>> CreateTopicAsync(TopicCreateViewModel vm, CancellationToken ct = default)
        => adminClient.CreateTopicAsync(vm, ct);

    public Task<OperationResult<TopicDetailDto>> GetTopicDetailAsync(string topicName, CancellationToken ct = default)
        => adminClient.GetTopicDetailAsync(topicName, ct);

    public Task<OperationResult<bool>> ProduceMessageAsync(ProduceMessageViewModel vm, CancellationToken ct = default)
        => adminClient.ProduceMessageAsync(vm, ct);

    public Task<OperationResult<PagedResult<MessageDto>>> GetMessagesAsync(string topicName, MessageFilterViewModel filter, CancellationToken ct = default)
        => adminClient.GetMessagesAsync(topicName, filter, ct);

    public Task<OperationResult<bool>> DeleteTopicAsync(string topicName, CancellationToken ct = default)
        => adminClient.DeleteTopicAsync(topicName, ct);
}

internal sealed class NodeWizardSmokeTestService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly INodeWizardSmokeTestClient _client;
    private readonly TimeSpan _timeout;
    private readonly TimeSpan _pollInterval;

    public NodeWizardSmokeTestService(INodeWizardSmokeTestClient client)
        : this(client, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(1))
    {
    }

    internal NodeWizardSmokeTestService(INodeWizardSmokeTestClient client, TimeSpan timeout, TimeSpan pollInterval)
    {
        _client = client;
        _timeout = timeout > TimeSpan.Zero ? timeout : TimeSpan.FromSeconds(15);
        _pollInterval = pollInterval > TimeSpan.Zero ? pollInterval : TimeSpan.FromSeconds(1);
    }

    public async Task<NodeWizardSmokeTestResult> RunAsync(NodeWizardDraft draft, IReadOnlyList<NodeSummaryDto> clusterNodes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(clusterNodes);

        var topicName = BuildTopicName(draft.NodeId);
        var messageKey = $"wizard-smoke-{Guid.NewGuid():N}";
        var messageId = Guid.NewGuid().ToString("N");
        var producedAt = DateTimeOffset.UtcNow;
        var topicCreated = false;

        var createResult = await _client.CreateTopicAsync(new TopicCreateViewModel
        {
            TopicName = topicName,
            PartitionCount = Math.Max(1, clusterNodes.Count),
            ReplicationFactor = Math.Max(1, draft.ReplicationFactor),
        }, ct).ConfigureAwait(false);

        if (!createResult.IsSuccess)
        {
            return new NodeWizardSmokeTestResult(
                NodeWizardValidationSeverity.Error,
                createResult.ErrorMessage ?? $"Failed to create smoke-test topic '{topicName}'.",
                topicName,
                messageKey,
                CleanupSucceeded: true);
        }

        topicCreated = true;

        var partitionSelection = await WaitForTargetPartitionAsync(topicName, draft.NodeId, ct).ConfigureAwait(false);
        if (partitionSelection.Partition is null)
        {
            var cleanup = await CleanupTopicAsync(topicCreated, topicName, ct).ConfigureAwait(false);
            return new NodeWizardSmokeTestResult(
                NodeWizardValidationSeverity.Error,
                AppendCleanupMessage(partitionSelection.ErrorMessage ?? $"No smoke-test partition was assigned to node '{draft.NodeId}'.", cleanup.Message),
                topicName,
                messageKey,
                cleanup.Success);
        }

        var produceResult = await _client.ProduceMessageAsync(new ProduceMessageViewModel
        {
            Topic = topicName,
            PartitionId = partitionSelection.Partition.PartitionId,
            Key = messageKey,
            Value = JsonSerializer.Serialize(new
            {
                check = "node-wizard-smoke",
                nodeId = draft.NodeId,
                messageId,
                producedAtUtc = producedAt,
            }, JsonOptions),
            Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["x-beep-node-wizard-check"] = "smoke",
                ["x-beep-node-id"] = draft.NodeId,
            },
        }, ct).ConfigureAwait(false);

        if (!produceResult.IsSuccess)
        {
            var cleanup = await CleanupTopicAsync(topicCreated, topicName, ct).ConfigureAwait(false);
            return new NodeWizardSmokeTestResult(
                NodeWizardValidationSeverity.Error,
                AppendCleanupMessage(produceResult.ErrorMessage ?? $"Failed to publish smoke-test message to '{topicName}'.", cleanup.Message),
                topicName,
                messageKey,
                cleanup.Success);
        }

        var observation = await WaitForMessageAsync(topicName, messageKey, messageId, producedAt, ct).ConfigureAwait(false);
        var cleanupResult = await CleanupTopicAsync(topicCreated, topicName, ct).ConfigureAwait(false);

        if (!observation.Success)
        {
            return new NodeWizardSmokeTestResult(
                NodeWizardValidationSeverity.Error,
                AppendCleanupMessage(observation.ErrorMessage ?? $"Timed out waiting for smoke-test message '{messageKey}'.", cleanupResult.Message),
                topicName,
                messageKey,
                cleanupResult.Success);
        }

        var successMessage = $"Published and read back a smoke-test message on partition {partitionSelection.Partition.PartitionId} for node '{draft.NodeId}' using temporary topic '{topicName}'.";
        if (!cleanupResult.Success)
        {
            return new NodeWizardSmokeTestResult(
                NodeWizardValidationSeverity.Warning,
                AppendCleanupMessage(successMessage, cleanupResult.Message),
                topicName,
                messageKey,
                cleanupResult.Success);
        }

        return new NodeWizardSmokeTestResult(
            NodeWizardValidationSeverity.Info,
            successMessage,
            topicName,
            messageKey,
            cleanupResult.Success);
    }

    private async Task<(bool Success, string? Message)> CleanupTopicAsync(bool topicCreated, string topicName, CancellationToken ct)
    {
        if (!topicCreated)
            return (true, null);

        var deleteResult = await _client.DeleteTopicAsync(topicName, ct).ConfigureAwait(false);
        if (deleteResult.IsSuccess && deleteResult.Value)
            return (true, null);

        return (false, deleteResult.ErrorMessage ?? $"Smoke-test topic '{topicName}' could not be deleted automatically.");
    }

    private async Task<(PartitionInfoDto? Partition, string? ErrorMessage)> WaitForTargetPartitionAsync(string topicName, string nodeId, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow + _timeout;
        string? lastError = null;

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            var topicResult = await _client.GetTopicDetailAsync(topicName, ct).ConfigureAwait(false);
            if (topicResult.IsSuccess && topicResult.Value is not null)
            {
                var partition = topicResult.Value.Partitions.FirstOrDefault(partition => IsNodeAssigned(partition, nodeId));
                if (partition is not null)
                    return (partition, null);

                lastError = $"Smoke-test topic '{topicName}' was created, but no partition was assigned to node '{nodeId}'.";
            }
            else
            {
                lastError = topicResult.ErrorMessage ?? $"Failed to inspect smoke-test topic '{topicName}'.";
            }

            if (DateTimeOffset.UtcNow >= deadline)
                break;

            await Task.Delay(_pollInterval, ct).ConfigureAwait(false);
        }

        return (null, lastError);
    }

    private async Task<(bool Success, string? ErrorMessage)> WaitForMessageAsync(
        string topicName,
        string messageKey,
        string messageId,
        DateTimeOffset producedAt,
        CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow + _timeout;
        var filter = new MessageFilterViewModel
        {
            PageSize = 25,
            KeyFilter = messageKey,
            FromTimestamp = producedAt.AddSeconds(-5),
        };

        string? lastError = null;

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            var messagesResult = await _client.GetMessagesAsync(topicName, filter, ct).ConfigureAwait(false);
            if (messagesResult.IsSuccess)
            {
                var items = messagesResult.Value?.Items ?? [];
                if (items.Any(message => string.Equals(message.Key, messageKey, StringComparison.Ordinal)
                    && !string.IsNullOrWhiteSpace(message.Value)
                    && message.Value.Contains(messageId, StringComparison.Ordinal)))
                {
                    return (true, null);
                }
            }
            else
            {
                lastError = messagesResult.ErrorMessage ?? $"Failed to read smoke-test messages from '{topicName}'.";
            }

            if (DateTimeOffset.UtcNow >= deadline)
                break;

            await Task.Delay(_pollInterval, ct).ConfigureAwait(false);
        }

        return (false, lastError ?? $"Timed out waiting for smoke-test message '{messageKey}' on topic '{topicName}'.");
    }

    private static string AppendCleanupMessage(string primary, string? cleanup)
        => string.IsNullOrWhiteSpace(cleanup) ? primary : $"{primary} {cleanup}";

    private static bool IsNodeAssigned(PartitionInfoDto partition, string nodeId)
        => string.Equals(partition.LeaderNodeId, nodeId, StringComparison.OrdinalIgnoreCase)
            || partition.ReplicaNodeIds.Any(replica => string.Equals(replica, nodeId, StringComparison.OrdinalIgnoreCase));

    private static string BuildTopicName(string nodeId)
    {
        var normalized = string.IsNullOrWhiteSpace(nodeId)
            ? "node"
            : new string(nodeId.Trim().ToLowerInvariant().Select(static ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray()).Trim('-');

        if (string.IsNullOrWhiteSpace(normalized))
            normalized = "node";

        if (normalized.Length > 24)
            normalized = normalized[..24];

        var suffix = Guid.NewGuid().ToString("N")[..12];
        return $"wizard-smoke-{normalized}-{suffix}";
    }
}