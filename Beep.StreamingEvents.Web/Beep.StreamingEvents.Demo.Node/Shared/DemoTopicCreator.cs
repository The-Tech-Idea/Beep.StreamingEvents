using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Demo.Shared;

internal static class DemoTopicCreator
{
    public static IReadOnlyList<TopicDescriptor> CreateClusterDemoTopics(int partitionCount = 1)
        => DemoTopicBootstrapper.CreateClusterDemoTopics(partitionCount);

    public static IReadOnlyList<TopicDescriptor> CreateTopics(
        IEnumerable<string> topicNames,
        int partitionCount = 1,
        string fallbackOwnerService = "demo-runtime")
        => DemoTopicBootstrapper.CreateDescriptors(topicNames, partitionCount, fallbackOwnerService);

    public static Task EnsureTopicsAsync(
        EventStreamingCoordinator coordinator,
        IEnumerable<TopicDescriptor> descriptors,
        CancellationToken cancellationToken = default)
        => DemoTopicBootstrapper.EnsureTopicsAsync(coordinator, descriptors, cancellationToken);

    public static Task WaitForTopicsAsync(
        EventStreamingCoordinator coordinator,
        IStreamStorageProvider storageProvider,
        IEnumerable<TopicDescriptor> descriptors,
        TimeSpan? pollInterval = null,
        CancellationToken cancellationToken = default)
        => DemoTopicBootstrapper.WaitForTopicsAsync(
            coordinator,
            storageProvider,
            descriptors,
            pollInterval,
            cancellationToken);
}