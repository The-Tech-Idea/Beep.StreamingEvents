using Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Cluster;

public sealed class NodeWizardSmokeTestServiceTest
{
    [Fact]
    public async Task RunAsync_WhenMessageRoundTripSucceeds_ReturnsInfo()
    {
        var client = new StubSmokeTestClient();

        var service = new NodeWizardSmokeTestService(client, TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(1));

        var result = await service.RunAsync(new NodeWizardDraft
        {
            NodeId = "node-broker-1",
            ReplicationFactor = 1,
        }, [new NodeSummaryDto { NodeId = "node-broker-1" }]);

        Assert.True(result.IsSuccess);
        Assert.Equal(NodeWizardValidationSeverity.Info, result.Severity);
        Assert.True(client.CreateCalled);
        Assert.True(client.ProduceCalled);
        Assert.True(client.DeleteCalled);
        Assert.Equal(0, client.LastProducedMessage?.PartitionId);
    }

    [Fact]
    public async Task RunAsync_WhenMessageIsNotObserved_ReturnsError()
    {
        var client = new StubSmokeTestClient { EchoProducedMessage = false };
        var service = new NodeWizardSmokeTestService(client, TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(1));

        var result = await service.RunAsync(new NodeWizardDraft
        {
            NodeId = "node-broker-1",
            ReplicationFactor = 1,
        }, [new NodeSummaryDto { NodeId = "node-broker-1" }]);

        Assert.False(result.IsSuccess);
        Assert.Equal(NodeWizardValidationSeverity.Error, result.Severity);
        Assert.Contains("Timed out", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(client.DeleteCalled);
    }

    [Fact]
    public async Task RunAsync_WhenCleanupFails_ReturnsWarning()
    {
        var client = new StubSmokeTestClient
        {
            EchoProducedMessage = true,
            DeleteResult = OperationResult<bool>.Fail("cleanup failed", 500),
        };

        var service = new NodeWizardSmokeTestService(client, TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(1));

        var result = await service.RunAsync(new NodeWizardDraft
        {
            NodeId = "node-broker-1",
            ReplicationFactor = 1,
        }, [new NodeSummaryDto { NodeId = "node-broker-1" }]);

        Assert.True(result.IsSuccess);
        Assert.Equal(NodeWizardValidationSeverity.Warning, result.Severity);
        Assert.Contains("cleanup failed", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RunAsync_WhenTopicIsNotAssignedToNode_ReturnsError()
    {
        var client = new StubSmokeTestClient
        {
            AssignedNodeId = "node-other",
        };
        var service = new NodeWizardSmokeTestService(client, TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(1));

        var result = await service.RunAsync(new NodeWizardDraft
        {
            NodeId = "node-broker-1",
            ReplicationFactor = 1,
        },
        [
            new NodeSummaryDto { NodeId = "node-broker-1" },
            new NodeSummaryDto { NodeId = "node-other" },
        ]);

        Assert.False(result.IsSuccess);
        Assert.Equal(NodeWizardValidationSeverity.Error, result.Severity);
        Assert.Contains("no partition was assigned", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class StubSmokeTestClient : INodeWizardSmokeTestClient
    {
        public bool EchoProducedMessage { get; set; } = true;
        public string AssignedNodeId { get; set; } = "node-broker-1";
        public bool CreateCalled { get; private set; }
        public bool ProduceCalled { get; private set; }
        public bool DeleteCalled { get; private set; }
        public ProduceMessageViewModel? LastProducedMessage { get; private set; }
        private string? LastCreatedTopicName { get; set; }
        public OperationResult<TopicDetailDto> CreateResult { get; set; } = OperationResult<TopicDetailDto>.Ok(new TopicDetailDto());
        public OperationResult<bool> ProduceResult { get; set; } = OperationResult<bool>.Ok(true);
        public OperationResult<bool> DeleteResult { get; set; } = OperationResult<bool>.Ok(true);

        public Task<OperationResult<TopicDetailDto>> CreateTopicAsync(TopicCreateViewModel vm, CancellationToken ct = default)
        {
            CreateCalled = true;
            LastCreatedTopicName = vm.TopicName;
            return Task.FromResult(CreateResult);
        }

        public Task<OperationResult<TopicDetailDto>> GetTopicDetailAsync(string topicName, CancellationToken ct = default)
        {
            var result = new TopicDetailDto
            {
                Name = topicName,
                Partitions = string.Equals(topicName, LastCreatedTopicName, StringComparison.Ordinal)
                    ?
                    [
                        new PartitionInfoDto
                        {
                            PartitionId = 0,
                            LeaderNodeId = AssignedNodeId,
                            ReplicaNodeIds = [AssignedNodeId],
                            InSyncReplicaIds = [AssignedNodeId],
                        },
                    ]
                    : [],
            };

            return Task.FromResult(OperationResult<TopicDetailDto>.Ok(result));
        }

        public Task<OperationResult<bool>> ProduceMessageAsync(ProduceMessageViewModel vm, CancellationToken ct = default)
        {
            ProduceCalled = true;
            LastProducedMessage = vm;
            return Task.FromResult(ProduceResult);
        }

        public Task<OperationResult<PagedResult<MessageDto>>> GetMessagesAsync(string topicName, MessageFilterViewModel filter, CancellationToken ct = default)
        {
            MessageDto[] items = EchoProducedMessage
                && LastProducedMessage is not null
                && string.Equals(LastProducedMessage.Topic, topicName, StringComparison.Ordinal)
                && (string.IsNullOrWhiteSpace(filter.KeyFilter) || string.Equals(LastProducedMessage.Key, filter.KeyFilter, StringComparison.Ordinal))
                    ?
                    [
                        new MessageDto
                        {
                            Topic = topicName,
                            Key = LastProducedMessage.Key,
                            Value = LastProducedMessage.Value,
                            Timestamp = DateTimeOffset.UtcNow,
                        },
                    ]
                    : [];

            return Task.FromResult(OperationResult<PagedResult<MessageDto>>.Ok(PagedResult<MessageDto>.From(items, items.Length, 1, filter.PageSize)));
        }

        public Task<OperationResult<bool>> DeleteTopicAsync(string topicName, CancellationToken ct = default)
        {
            DeleteCalled = true;
            return Task.FromResult(DeleteResult);
        }
    }
}