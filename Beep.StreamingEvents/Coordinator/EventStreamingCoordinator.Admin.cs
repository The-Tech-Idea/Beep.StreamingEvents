using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Admin pass-through partial. Every method is an explicit <see cref="IBrokerAdminClient"/>
    /// interface implementation that delegates to <see cref="StreamBrokerAdminOperations"/>.
    /// No business logic lives here — caching, auth, and validation belong in interceptors.
    /// </summary>
    public partial class EventStreamingCoordinator
    {
        // Injected optionally; null when no admin capability is wired.
        private readonly IBrokerAdminClient _adminClient;

        /// <summary>Indicates whether an <see cref="IBrokerAdminClient"/> was supplied at construction time.</summary>
        public bool HasAdminClient => _adminClient != null;

        // Keep broker-admin compatibility via the interface while routing the
        // actual delegation through StreamBrokerAdminOperations.
        Task<IReadOnlyList<ConsumerGroupSummary>> IBrokerAdminClient.ListConsumerGroupsAsync(
            CancellationToken cancellationToken) =>
            AdminOperations.ListConsumerGroupsAsync(cancellationToken);

        Task<ConsumerGroupInfo> IBrokerAdminClient.DescribeConsumerGroupAsync(
            string groupId,
            CancellationToken cancellationToken) =>
            AdminOperations.DescribeConsumerGroupAsync(groupId, cancellationToken);

        Task<IReadOnlyList<PartitionOffsetResult>> IBrokerAdminClient.GetCommittedOffsetsAsync(
            string groupId,
            string topic,
            CancellationToken cancellationToken) =>
            AdminOperations.GetCommittedOffsetsAsync(groupId, topic, cancellationToken);

        Task IBrokerAdminClient.ResetOffsetsAsync(
            ResetOffsetsRequest request,
            CancellationToken cancellationToken) =>
            AdminOperations.ResetOffsetsAsync(request, cancellationToken);

        Task<TopicPartitionInfo> IBrokerAdminClient.DescribeTopicAsync(
            string topicName,
            CancellationToken cancellationToken) =>
            AdminOperations.DescribeTopicAsync(topicName, cancellationToken);

        Task<ClusterInfo> IBrokerAdminClient.DescribeClusterAsync(
            CancellationToken cancellationToken) =>
            AdminOperations.DescribeClusterAsync(cancellationToken);

        Task IBrokerAdminClient.AlterTopicConfigAsync(
            AlterTopicConfigRequest request,
            CancellationToken cancellationToken) =>
            AdminOperations.AlterTopicConfigAsync(request, cancellationToken);

        Task<IReadOnlyList<PartitionOffsetResult>> IBrokerAdminClient.ListOffsetsForTimestampAsync(
            ListOffsetsRequest request,
            CancellationToken cancellationToken) =>
            AdminOperations.ListOffsetsForTimestampAsync(request, cancellationToken);

        Task IBrokerAdminClient.CreateAclAsync(
            AclBinding binding,
            CancellationToken cancellationToken) =>
            AdminOperations.CreateAclAsync(binding, cancellationToken);

        Task IBrokerAdminClient.DeleteAclAsync(
            AclBinding binding,
            CancellationToken cancellationToken) =>
            AdminOperations.DeleteAclAsync(binding, cancellationToken);
    }
}
