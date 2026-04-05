using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents;

/// <summary>
/// Narrow broker-admin delegation surface used by the coordinator and host wiring.
/// Keeps broker-admin pass-through logic out of the concrete coordinator API.
/// </summary>
internal sealed class StreamBrokerAdminOperations : IBrokerAdminClient
{
    private readonly IBrokerAdminClient? _adminClient;

    public StreamBrokerAdminOperations(IBrokerAdminClient? adminClient)
    {
        _adminClient = adminClient;
    }

    public Task<IReadOnlyList<ConsumerGroupSummary>> ListConsumerGroupsAsync(
        CancellationToken cancellationToken = default) =>
        RequireClient().ListConsumerGroupsAsync(cancellationToken);

    public Task<ConsumerGroupInfo> DescribeConsumerGroupAsync(
        string groupId,
        CancellationToken cancellationToken = default) =>
        RequireClient().DescribeConsumerGroupAsync(groupId, cancellationToken);

    public Task<IReadOnlyList<PartitionOffsetResult>> GetCommittedOffsetsAsync(
        string groupId,
        string topic,
        CancellationToken cancellationToken = default) =>
        RequireClient().GetCommittedOffsetsAsync(groupId, topic, cancellationToken);

    [Obsolete("Use GetCommittedOffsetsAsync instead. This alias will be removed in a future version.")]
    public Task<IReadOnlyList<PartitionOffsetResult>> GetConsumerGroupOffsetsAsync(
        string groupId,
        string topic,
        CancellationToken cancellationToken = default) =>
        GetCommittedOffsetsAsync(groupId, topic, cancellationToken);

    public Task ResetOffsetsAsync(
        ResetOffsetsRequest request,
        CancellationToken cancellationToken = default) =>
        RequireClient().ResetOffsetsAsync(request, cancellationToken);

    [Obsolete("Use ResetOffsetsAsync instead. This alias will be removed in a future version.")]
    public Task ResetConsumerGroupAsync(
        ResetOffsetsRequest request,
        CancellationToken cancellationToken = default) =>
        ResetOffsetsAsync(request, cancellationToken);

    public Task<TopicPartitionInfo> DescribeTopicAsync(
        string topicName,
        CancellationToken cancellationToken = default) =>
        RequireClient().DescribeTopicAsync(topicName, cancellationToken);

    public Task<ClusterInfo> DescribeClusterAsync(CancellationToken cancellationToken = default) =>
        RequireClient().DescribeClusterAsync(cancellationToken);

    public Task AlterTopicConfigAsync(
        AlterTopicConfigRequest request,
        CancellationToken cancellationToken = default) =>
        RequireClient().AlterTopicConfigAsync(request, cancellationToken);

    public Task<IReadOnlyList<PartitionOffsetResult>> ListOffsetsForTimestampAsync(
        ListOffsetsRequest request,
        CancellationToken cancellationToken = default) =>
        RequireClient().ListOffsetsForTimestampAsync(request, cancellationToken);

    public Task CreateAclAsync(AclBinding binding, CancellationToken cancellationToken = default) =>
        RequireClient().CreateAclAsync(binding, cancellationToken);

    public Task DeleteAclAsync(AclBinding binding, CancellationToken cancellationToken = default) =>
        RequireClient().DeleteAclAsync(binding, cancellationToken);

    private IBrokerAdminClient RequireClient()
    {
        return _adminClient ?? throw new InvalidOperationException(
            "No IBrokerAdminClient has been registered with this coordinator. " +
            "Pass an instance via the constructor overload that accepts IBrokerAdminClient.");
    }
}