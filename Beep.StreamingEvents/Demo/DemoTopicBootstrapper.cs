using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents;

public static class DemoTopicBootstrapper
{
    private static readonly string[] ApiServiceTopicNames = ["orders", "sensors", "analytics", "heartbeat"];
    private static readonly string[] ClusterDemoTopicNames = ["heartbeat", "orders", "sensors", "analytics", "payments", "inventory", "user-events"];

    public static IReadOnlyList<string> GetApiServiceTopicNames() => ApiServiceTopicNames;

    public static IReadOnlyList<string> GetClusterDemoTopicNames() => ClusterDemoTopicNames;

    public static IReadOnlyList<TopicDescriptor> CreateApiServiceTopics(int partitionCount = 1) =>
        CreateDescriptors(ApiServiceTopicNames, partitionCount);

    public static IReadOnlyList<TopicDescriptor> CreateClusterDemoTopics(int partitionCount = 1) =>
        CreateDescriptors(ClusterDemoTopicNames, partitionCount);

    public static IReadOnlyList<TopicDescriptor> CreateDescriptors(
        IEnumerable<string> topicNames,
        int partitionCount = 1,
        string fallbackOwnerService = "demo-runtime")
    {
        ArgumentNullException.ThrowIfNull(topicNames);
        ArgumentOutOfRangeException.ThrowIfLessThan(partitionCount, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(fallbackOwnerService);

        return topicNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => CreateDescriptor(name, partitionCount, fallbackOwnerService))
            .ToArray();
    }

    public static async Task EnsureTopicsAsync(
        EventStreamingCoordinator coordinator,
        IEnumerable<TopicDescriptor> descriptors,
        CancellationToken cancellationToken = default)
        => await EnsureTopicsAsync((IStreamTopicBootstrapRuntime)coordinator, descriptors, cancellationToken).ConfigureAwait(false);

    public static async Task WaitForTopicsAsync(
        EventStreamingCoordinator coordinator,
        IStreamStorageProvider storageProvider,
        IEnumerable<TopicDescriptor> descriptors,
        TimeSpan? pollInterval = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        ArgumentNullException.ThrowIfNull(storageProvider);
        ArgumentNullException.ThrowIfNull(descriptors);

        var pending = descriptors
            .Where(descriptor => descriptor is not null && !string.IsNullOrWhiteSpace(descriptor.ResolvedTopicName))
            .GroupBy(descriptor => descriptor.ResolvedTopicName, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToDictionary(descriptor => descriptor.ResolvedTopicName, StringComparer.OrdinalIgnoreCase);

        if (pending.Count == 0)
            return;

        var delay = pollInterval ?? TimeSpan.FromSeconds(1);

        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            foreach (var topicName in pending.Keys.ToArray())
            {
                if (!await storageProvider.TopicExistsAsync(topicName, cancellationToken).ConfigureAwait(false))
                    continue;

                coordinator.RegisterTopic(pending[topicName]);
                pending.Remove(topicName);
            }

            if (pending.Count == 0)
                return;

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }
    }

    internal static async Task EnsureTopicsAsync(
        IStreamTopicBootstrapRuntime runtime,
        IEnumerable<TopicDescriptor> descriptors,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(descriptors);

        foreach (var descriptor in descriptors)
        {
            runtime.RegisterTopic(descriptor);
            await runtime.EnsureTopicAsync(descriptor.TopicName, cancellationToken).ConfigureAwait(false);
        }
    }

    internal static async Task<int> ProvisionTopicsAsync(
        IStreamStorageProvider storageProvider,
        IEnumerable<TopicDescriptor> descriptors,
        IStreamTopicBootstrapRuntime? runtime = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(storageProvider);
        ArgumentNullException.ThrowIfNull(descriptors);

        var created = 0;

        foreach (var descriptor in descriptors)
        {
            var exists = await storageProvider.TopicExistsAsync(descriptor.TopicName, cancellationToken).ConfigureAwait(false);

            if (runtime is not null)
            {
                runtime.RegisterTopic(descriptor);
                await runtime.EnsureTopicAsync(descriptor.TopicName, cancellationToken).ConfigureAwait(false);
            }
            else if (!exists)
            {
                await storageProvider.CreateTopicAsync(
                    descriptor.TopicName,
                    descriptor.PartitionCount,
                    TopicStorageConfig.Default,
                    cancellationToken).ConfigureAwait(false);
            }

            if (!exists)
                created++;
        }

        return created;
    }

    private static TopicDescriptor CreateDescriptor(string topicName, int partitionCount, string fallbackOwnerService) => topicName switch
    {
        "heartbeat" => new TopicDescriptor
        {
            TopicName = "heartbeat",
            Domain = "system",
            Aggregate = "node",
            EventName = "heartbeat",
            OwnerService = "demo-runtime",
            PartitionCount = partitionCount,
        },
        "orders" => new TopicDescriptor
        {
            TopicName = "orders",
            Domain = "commerce",
            Aggregate = "order",
            EventName = "placed",
            OwnerService = "demo-runtime",
            PartitionCount = partitionCount,
        },
        "sensors" => new TopicDescriptor
        {
            TopicName = "sensors",
            Domain = "telemetry",
            Aggregate = "sensor",
            EventName = "reading",
            OwnerService = "demo-runtime",
            PartitionCount = partitionCount,
        },
        "analytics" => new TopicDescriptor
        {
            TopicName = "analytics",
            Domain = "experience",
            Aggregate = "page",
            EventName = "viewed",
            OwnerService = "demo-runtime",
            PartitionCount = partitionCount,
        },
        "payments" => new TopicDescriptor
        {
            TopicName = "payments",
            Domain = "commerce",
            Aggregate = "payment",
            EventName = "processed",
            OwnerService = "demo-runtime",
            PartitionCount = partitionCount,
        },
        "inventory" => new TopicDescriptor
        {
            TopicName = "inventory",
            Domain = "commerce",
            Aggregate = "stock",
            EventName = "updated",
            OwnerService = "demo-runtime",
            PartitionCount = partitionCount,
        },
        "user-events" => new TopicDescriptor
        {
            TopicName = "user-events",
            Domain = "identity",
            Aggregate = "user",
            EventName = "activity",
            OwnerService = "demo-runtime",
            PartitionCount = partitionCount,
        },
        _ => new TopicDescriptor
        {
            TopicName = topicName,
            OwnerService = fallbackOwnerService,
            PartitionCount = partitionCount,
        }
    };
}