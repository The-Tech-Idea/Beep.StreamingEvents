using System.Text.Json;

namespace Beep.StreamingEvents.Web.Web.Services.UX;

public record HelpEntry
{
    public string Key { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public string? DocUrl { get; init; }
    public string Category { get; init; } = string.Empty;
}

public interface IHelpContentService
{
    HelpEntry? GetHelp(string key);
    IEnumerable<HelpEntry> GetHelpForCategory(string category);
    IEnumerable<HelpEntry> GetAll();
}

public sealed class HelpContentService : IHelpContentService
{
    private readonly Dictionary<string, HelpEntry> _entries = new();

    public HelpContentService() => LoadDefaultHelp();

    public HelpEntry? GetHelp(string key) =>
        _entries.TryGetValue(key, out var entry) ? entry : null;

    public IEnumerable<HelpEntry> GetHelpForCategory(string category) =>
        _entries.Values.Where(e => e.Category.Equals(category, StringComparison.OrdinalIgnoreCase));

    public IEnumerable<HelpEntry> GetAll() => _entries.Values;

    private void LoadDefaultHelp()
    {
        var defaults = new[]
        {
            new HelpEntry
            {
                Key = "topic",
                Title = "What is a Topic?",
                Summary = "A topic is a named channel where messages are published and consumed.",
                Detail = "Topics are the core building block of streaming events. Producers publish messages to topics, and consumers read messages from topics. Each topic can have multiple partitions for parallel processing.",
                Category = "topics"
            },
            new HelpEntry
            {
                Key = "topic.partitions",
                Title = "What are Partitions?",
                Summary = "Partitions split a topic into parallel channels for throughput.",
                Detail = "Each partition is an ordered, immutable sequence of messages. More partitions allow higher throughput since consumers can read from multiple partitions in parallel.",
                Category = "topics"
            },
            new HelpEntry
            {
                Key = "topic.retention",
                Title = "What is Retention?",
                Summary = "Retention defines how long messages are stored before being deleted.",
                Detail = "Retention policies control how long messages remain available. After the retention period expires, messages are automatically deleted to free storage space.",
                Category = "topics"
            },
            new HelpEntry
            {
                Key = "consumer.group",
                Title = "What is a Consumer Group?",
                Summary = "A consumer group allows multiple consumers to share the work of reading from a topic.",
                Detail = "Each consumer group reads every message in a topic exactly once. Within a group, each partition is assigned to exactly one consumer, enabling parallel processing.",
                Category = "consumers"
            },
            new HelpEntry
            {
                Key = "consumer.offset",
                Title = "What is an Offset?",
                Summary = "An offset is the position of a message within a partition.",
                Detail = "Each message in a partition has a unique sequential offset. Consumers track their current offset to know where to resume reading after a restart.",
                Category = "consumers"
            },
            new HelpEntry
            {
                Key = "consumer.lag",
                Title = "What is Consumer Lag?",
                Summary = "Lag is the number of messages a consumer has not yet processed.",
                Detail = "Consumer lag measures how far behind a consumer is from the latest message. High lag may indicate processing bottlenecks or that consumers need to scale up.",
                Category = "consumers"
            },
            new HelpEntry
            {
                Key = "message.key",
                Title = "What is a Message Key?",
                Summary = "A key determines which partition a message is sent to.",
                Detail = "Messages with the same key always go to the same partition, ensuring ordering for related messages. Keys are also used for message routing and deduplication.",
                Category = "messages"
            },
            new HelpEntry
            {
                Key = "schema",
                Title = "What is a Schema?",
                Summary = "A schema defines the structure and validation rules for messages.",
                Detail = "Schemas ensure data consistency by validating messages before they are published. They support evolution through compatibility modes (backward, forward, full).",
                Category = "schemas"
            },
            new HelpEntry
            {
                Key = "dlq",
                Title = "What is a Dead Letter Queue?",
                Summary = "A DLQ stores messages that failed processing after multiple retries.",
                Detail = "When a message cannot be processed successfully, it is moved to the Dead Letter Queue for manual inspection. You can retry, purge, or reprocess DLQ messages.",
                Category = "reliability"
            },
            new HelpEntry
            {
                Key = "saga",
                Title = "What is a Saga?",
                Summary = "A saga coordinates distributed transactions across multiple services.",
                Detail = "Sagas ensure data consistency by breaking a transaction into steps, each with a compensating action. If any step fails, compensating actions undo previous steps.",
                Category = "reliability"
            },
            new HelpEntry
            {
                Key = "connector",
                Title = "What is a Connector?",
                Summary = "Connectors integrate external systems with streaming topics.",
                Detail = "Source connectors read data from external systems and publish to topics. Sink connectors read from topics and write data to external systems.",
                Category = "platform"
            },
            new HelpEntry
            {
                Key = "partition.leader",
                Title = "What is a Leader Partition?",
                Summary = "The leader handles all reads and writes for a partition.",
                Detail = "Each partition has one leader and zero or more followers. The leader handles all client requests, while followers replicate the data for fault tolerance.",
                Category = "cluster"
            }
        };

        foreach (var entry in defaults)
            _entries[entry.Key] = entry;
    }
}
