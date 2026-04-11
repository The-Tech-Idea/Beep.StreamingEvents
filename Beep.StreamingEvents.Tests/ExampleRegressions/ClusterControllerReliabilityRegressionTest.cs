using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class ClusterControllerReliabilityRegressionTest
{
    [Fact]
    public async Task StartAsync_HeartbeatMonitorFailure_LogsWarning_AndContinuesWithNextNode()
    {
        var logger = new TestLogger<ClusterController>();
        var leaderElection = new ScriptedLeaderElection();
        var metadata = new ClusterMetadataStore();
        var config = CreateConfig();
        var controller = new ClusterController(
            leaderElection,
            metadata,
            new PartitionAssigner(),
            config,
            "controller-1",
            logger,
            DelayBrieflyAsync);

        SeedDeadNode(metadata, "node-a", "topic-a");
        SeedDeadNode(metadata, "node-b", "topic-b");

        var completedFailovers = new ConcurrentBag<string>();
        var throwFirstNotification = 1;

        controller.NodeFailoverCompleted += (_, _) =>
        {
            if (Interlocked.Exchange(ref throwFirstNotification, 0) == 1)
                throw new InvalidOperationException("Injected failover observer failure");
        };

        controller.NodeFailoverCompleted += (_, args) => completedFailovers.Add(args.FailedNodeId);

        try
        {
            await controller.StartAsync();

            var completed = await WaitForAsync(
                () => completedFailovers.Count >= 1 &&
                      logger.Entries.Any(entry =>
                          entry.Level == LogLevel.Warning &&
                          entry.Message.Contains("heartbeat monitor failed", StringComparison.OrdinalIgnoreCase)),
                TimeSpan.FromSeconds(2));

            Assert.True(completed, "Expected the heartbeat monitor to log the transient failure and continue processing the next dead node.");
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("heartbeat monitor failed", StringComparison.OrdinalIgnoreCase) &&
                entry.Exception is InvalidOperationException invalidOperationException &&
                invalidOperationException.Message.Contains("Injected failover observer failure", StringComparison.Ordinal));
            Assert.Single(completedFailovers);
        }
        finally
        {
            await controller.StopAsync();
        }
    }

    [Fact]
    public async Task StartAsync_LeadershipRenewalFailure_LogsWarning_AndRetries()
    {
        var logger = new TestLogger<ClusterController>();
        var renewFailureInjected = 0;
        var leaderElection = new ScriptedLeaderElection
        {
            RenewLeadershipAsyncImpl = (_, _, _, _) =>
            {
                if (Interlocked.Exchange(ref renewFailureInjected, 1) == 0)
                    throw new InvalidOperationException("Injected leadership renewal failure");

                return Task.FromResult(true);
            }
        };

        var controller = new ClusterController(
            leaderElection,
            new ClusterMetadataStore(),
            new PartitionAssigner(),
            CreateConfig(),
            "controller-1",
            logger,
            DelayBrieflyAsync);

        try
        {
            await controller.StartAsync();

            var completed = await WaitForAsync(
                () => leaderElection.RenewLeadershipAsyncCallCount >= 2 &&
                      logger.Entries.Any(entry =>
                          entry.Level == LogLevel.Warning &&
                          entry.Message.Contains("leadership renewal failed", StringComparison.OrdinalIgnoreCase)),
                TimeSpan.FromSeconds(2));

            Assert.True(completed, "Expected the leadership renewal loop to log the transient failure and retry.");
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("leadership renewal failed", StringComparison.OrdinalIgnoreCase) &&
                entry.Exception is InvalidOperationException invalidOperationException &&
                invalidOperationException.Message.Contains("Injected leadership renewal failure", StringComparison.Ordinal));
            Assert.True(controller.IsActiveController);
        }
        finally
        {
            await controller.StopAsync();
        }
    }

    [Fact]
    public async Task RegisterNodeAsync_IncrementsIncarnation_AndRejectsStaleReRegistration()
    {
        var metadata = new ClusterMetadataStore();
        var controller = new ClusterController(
            new ScriptedLeaderElection(),
            metadata,
            new PartitionAssigner(),
            CreateConfig(),
            "controller-1");

        await controller.RegisterNodeAsync(new NodeRegistration
        {
            NodeId = "node-rejoin",
            ClusterId = "cluster-test",
            Role = NodeRole.Broker,
            RuntimeStatus = NodeStatus.Running,
            Endpoint = "inmemory://node-rejoin",
            LastHeartbeat = DateTime.UtcNow,
        });

        var first = metadata.GetNode("node-rejoin");
        Assert.NotNull(first);
        Assert.Equal(1, first!.Incarnation);
        Assert.Equal(NodeMembershipState.Active, first.MembershipState);

        await controller.RegisterNodeAsync(new NodeRegistration
        {
            NodeId = "node-rejoin",
            ClusterId = "cluster-test",
            Role = NodeRole.Broker,
            RuntimeStatus = NodeStatus.Running,
            Endpoint = "inmemory://node-rejoin",
            LastHeartbeat = DateTime.UtcNow,
        });

        var second = metadata.GetNode("node-rejoin");
        Assert.NotNull(second);
        Assert.Equal(2, second!.Incarnation);
        Assert.Equal(NodeMembershipState.Active, second.MembershipState);

        var stale = new NodeRegistration
        {
            NodeId = "node-rejoin",
            ClusterId = "cluster-test",
            Role = NodeRole.Broker,
            RuntimeStatus = NodeStatus.Running,
            Incarnation = 1,
            Endpoint = "inmemory://node-rejoin",
            LastHeartbeat = DateTime.UtcNow,
        };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => controller.RegisterNodeAsync(stale));

        Assert.Contains("Stale registration", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task HeartbeatAsync_UsesAcceptedIncarnation_AndRejectsStaleHeartbeat()
    {
        var metadata = new ClusterMetadataStore();
        var controller = new ClusterController(
            new ScriptedLeaderElection(),
            metadata,
            new PartitionAssigner(),
            CreateConfig(),
            "controller-1");

        await controller.RegisterNodeAsync(new NodeRegistration
        {
            NodeId = "node-heartbeat",
            ClusterId = "cluster-test",
            Role = NodeRole.Broker,
            RuntimeStatus = NodeStatus.Running,
            Endpoint = "inmemory://node-heartbeat",
            LastHeartbeat = DateTime.UtcNow.Subtract(TimeSpan.FromMinutes(1)),
        });

        var accepted = metadata.GetNode("node-heartbeat");
        Assert.NotNull(accepted);
        var incarnation = accepted!.Incarnation;
        var baseline = accepted.LastHeartbeat;

        await Task.Delay(TimeSpan.FromMilliseconds(10));
        await controller.HeartbeatAsync("node-heartbeat", incarnation);

        var refreshed = metadata.GetNode("node-heartbeat");
        Assert.NotNull(refreshed);
        Assert.True(refreshed!.LastHeartbeat > baseline);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => controller.HeartbeatAsync("node-heartbeat", incarnation - 1));

        Assert.Contains("Stale node operation", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static BeepStreamClusterConfig CreateConfig()
        => new()
        {
            ClusterId = "cluster-test",
            HealthCheckInterval = TimeSpan.FromMilliseconds(5),
            NodeDeadThreshold = TimeSpan.Zero,
            EnableAutoFailover = true,
            DefaultAssignmentStrategy = AssignmentStrategy.RoundRobin,
            InitialNodes = Array.Empty<BeepStreamNodeConfig>(),
            Replication = new ReplicationConfig
            {
                ReplicationFactor = 1,
                MinInSyncReplicas = 1,
                DefaultAcks = AcksMode.Leader
            }
        };

    private static void SeedDeadNode(ClusterMetadataStore metadata, string nodeId, string topicName)
    {
        metadata.RegisterNode(new NodeRegistration
        {
            NodeId = nodeId,
            ClusterId = "cluster-test",
            Role = NodeRole.Broker,
            RuntimeStatus = NodeStatus.Running,
            Endpoint = $"inmemory://{nodeId}",
            LastHeartbeat = DateTime.UtcNow.Subtract(TimeSpan.FromMinutes(5))
        });

        metadata.UpdateNodeMembershipState(nodeId, NodeMembershipState.Active, metadata.GetNode(nodeId)!.Incarnation);

        metadata.RegisterTopic(topicName, 1, 1);
        metadata.SetPartitionAssignment(new ClusterPartitionAssignment
        {
            Topic = topicName,
            Partition = 0,
            LeaderNodeId = nodeId,
            ReplicaNodeIds = new List<string> { nodeId },
            IsrNodeIds = new List<string> { nodeId }
        });
    }

    private static Task DelayBrieflyAsync(TimeSpan _, CancellationToken cancellationToken)
        => Task.Delay(TimeSpan.FromMilliseconds(5), cancellationToken);

    private static async Task<bool> WaitForAsync(Func<bool> predicate, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (predicate())
                return true;

            await Task.Delay(TimeSpan.FromMilliseconds(10));
        }

        return predicate();
    }
}

sealed class ScriptedLeaderElection : ILeaderElection
{
    private int _renewLeadershipAsyncCallCount;

    public Func<string, string, TimeSpan, CancellationToken, Task<bool>> TryBecomeLeaderAsyncImpl { get; init; }
        = static (_, _, _, _) => Task.FromResult(true);

    public Func<string, string, TimeSpan, CancellationToken, Task<bool>> RenewLeadershipAsyncImpl { get; init; }
        = static (_, _, _, _) => Task.FromResult(true);

    public int RenewLeadershipAsyncCallCount => _renewLeadershipAsyncCallCount;

    public Task<bool> TryBecomeLeaderAsync(
        string resourceName,
        string instanceId,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
        => TryBecomeLeaderAsyncImpl(resourceName, instanceId, ttl, cancellationToken);

    public Task ResignAsync(
        string resourceName,
        string instanceId,
        CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<string> GetCurrentLeaderAsync(
        string resourceName,
        CancellationToken cancellationToken = default)
        => Task.FromResult("controller-1");

    public Task<bool> IsLeaderAsync(
        string resourceName,
        string instanceId,
        CancellationToken cancellationToken = default)
        => Task.FromResult(true);

    public async IAsyncEnumerable<LeadershipChangedEventArgs> WatchLeadershipAsync(
        string resourceName,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        yield break;
    }

    public Task<bool> RenewLeadershipAsync(
        string resourceName,
        string instanceId,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _renewLeadershipAsyncCallCount);
        return RenewLeadershipAsyncImpl(resourceName, instanceId, ttl, cancellationToken);
    }
}