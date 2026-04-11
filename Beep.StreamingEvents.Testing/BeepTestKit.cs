using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Testing;

// ═══════════════════════════════════════════════════════════════════════════════
//  BeepTestKit — in-process test harness for stream functions and pipelines.
//  Creates a self-contained in-memory node, lets callers produce / consume /
//  assert, then tears down cleanly.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// In-process test harness. Create via <see cref="Create"/>, produce test messages,
/// consume results, and assert conditions.
/// </summary>
public sealed class BeepTestKit : IAsyncDisposable
{
    private readonly IBeepStreamNode _node;
    private readonly IBrokerAdapter _broker;
    private bool _disposed;

    private BeepTestKit(IBeepStreamNode node, IBrokerAdapter broker)
    {
        _node   = node;
        _broker = broker;
    }

    /// <summary>The underlying in-memory stream node.</summary>
    public IBeepStreamNode Node => _node;

    /// <summary>The mock broker backing this test kit.</summary>
    public MockBroker MockBroker => _broker as MockBroker;

    // ═════════════════════════════════════════════════════════════════════
    //  Factory
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>Create a self-contained in-memory test kit.</summary>
    public static BeepTestKit Create(string instanceId = null)
    {
        var broker = new MockBroker();
        var node   = BeepStreaming.CreateCustom(broker);
        return new BeepTestKit(node, broker);
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Produce
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>Produce a JSON-serialised message to a topic.</summary>
    public async Task ProduceAsync<T>(string topic, T payload, string partitionKey = null, CancellationToken ct = default)
    {
        await _broker.EnsureTopicAsync(new TopicDescriptor { TopicName = topic }, ct).ConfigureAwait(false);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload);
        var request = new BrokerPublishRequest
        {
            Topic          = topic,
            EventId        = Guid.NewGuid().ToString("N"),
            PayloadBytes   = bytes,
            ContentType    = "application/json",
            PartitionKey   = partitionKey,
            IdempotencyKey = Guid.NewGuid().ToString("N")
        };
        await _broker.PublishAsync(request, ct).ConfigureAwait(false);
    }

    /// <summary>Produce raw <see cref="BrokerPublishRequest"/> messages.</summary>
    public async Task ProduceRawAsync(string topic, params BrokerPublishRequest[] requests)
    {
        await _broker.EnsureTopicAsync(new TopicDescriptor { TopicName = topic }, default).ConfigureAwait(false);
        foreach (var r in requests)
            await _broker.PublishAsync(r, default).ConfigureAwait(false);
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Consume
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>Consume up to <paramref name="count"/> messages, waiting up to <paramref name="timeout"/>.</summary>
    public async Task<IReadOnlyList<BrokerMessage>> ConsumeAsync(
        string topic, int count, TimeSpan timeout, string consumerGroup = null, CancellationToken ct = default)
    {
        var result  = new List<BrokerMessage>();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        var request = new BrokerSubscribeRequest
        {
            Topic           = topic,
            ConsumerGroupId = consumerGroup ?? $"testkit-{Guid.NewGuid():N}",
            AutoCommit      = true
        };

        try
        {
            await foreach (var msg in _broker.SubscribeAsync(request, cts.Token).ConfigureAwait(false))
            {
                result.Add(msg);
                if (result.Count >= count) break;
            }
        }
        catch (OperationCanceledException) { /* timeout — return what we have */ }
        return result;
    }

    /// <summary>Consume and deserialise messages as <typeparamref name="T"/>.</summary>
    public async Task<IReadOnlyList<T>> ConsumeAsync<T>(string topic, int count, TimeSpan timeout, CancellationToken ct = default)
    {
        var raw = await ConsumeAsync(topic, count, timeout, ct: ct).ConfigureAwait(false);
        return raw.Select(m => JsonSerializer.Deserialize<T>(m.PayloadBytes)).ToList();
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Assertions
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>Assert that a topic contains exactly <paramref name="expectedCount"/> messages.</summary>
    public async Task AssertTopicCountAsync(string topic, int expectedCount, TimeSpan timeout = default)
    {
        if (timeout == default) timeout = TimeSpan.FromSeconds(5);
        var messages = await ConsumeAsync(topic, expectedCount + 1, timeout).ConfigureAwait(false);
        if (messages.Count != expectedCount)
            throw new TestKitAssertionException($"Expected {expectedCount} messages on '{topic}', but found {messages.Count}.");
    }

    /// <summary>Assert a condition on the Nth message in a topic.</summary>
    public async Task AssertMessageAsync(string topic, int index, Action<BrokerMessage> assertion, TimeSpan timeout = default)
    {
        if (timeout == default) timeout = TimeSpan.FromSeconds(5);
        var messages = await ConsumeAsync(topic, index + 1, timeout).ConfigureAwait(false);
        if (messages.Count <= index)
            throw new TestKitAssertionException($"Expected at least {index + 1} messages on '{topic}', but found {messages.Count}.");
        assertion(messages[index]);
    }

    /// <summary>Assert that a DLQ topic for the given topic is empty.</summary>
    public async Task AssertDlqEmptyAsync(string topic, TimeSpan timeout = default)
    {
        var dlqTopic = $"{topic}.dlq";
        if (timeout == default) timeout = TimeSpan.FromSeconds(2);
        var messages = await ConsumeAsync(dlqTopic, 1, timeout).ConfigureAwait(false);
        if (messages.Count > 0)
            throw new TestKitAssertionException($"Expected DLQ for '{topic}' to be empty, but found {messages.Count} message(s).");
    }

    /// <summary>Wait for a condition to become true within <paramref name="timeout"/>.</summary>
    public async Task WaitForConditionAsync(Func<Task<bool>> condition, TimeSpan timeout, string description = null)
    {
        using var cts = new CancellationTokenSource(timeout);
        while (!cts.IsCancellationRequested)
        {
            if (await condition().ConfigureAwait(false)) return;
            try { await Task.Delay(50, cts.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
        throw new TestKitAssertionException($"Condition not met within {timeout.TotalSeconds}s: {description ?? "unknown"}");
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Disposal
    // ═════════════════════════════════════════════════════════════════════

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await _node.DisposeAsync().ConfigureAwait(false);
    }
}

/// <summary>Thrown when a TestKit assertion fails.</summary>
public sealed class TestKitAssertionException : Exception
{
    public TestKitAssertionException(string message) : base(message) { }
}

// ═══════════════════════════════════════════════════════════════════════════════
//  MockBroker — fully in-memory implementation of IBrokerAdapter for tests.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// In-memory broker for unit and integration tests. Supports configurable
/// failures, delays, and publish history inspection.
/// </summary>
public sealed class MockBroker : IBrokerAdapter
{
    private readonly ConcurrentDictionary<string, List<BrokerMessage>> _topics = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, long> _offsets = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, long>> _consumerOffsets = new();

    // ── configurable behaviours ──────────────────────────────────────────
    private readonly ConcurrentDictionary<string, Exception> _publishFailures = new();
    private TimeSpan _publishDelay = TimeSpan.Zero;
    private TimeSpan _consumeDelay = TimeSpan.Zero;
    private bool _connected;

    public string BrokerType => "MockBroker";

    // ── configuration fluent API ─────────────────────────────────────────

    /// <summary>Add a latency to every publish call.</summary>
    public MockBroker WithPublishDelay(TimeSpan delay) { _publishDelay = delay; return this; }

    /// <summary>Make publishes to a specific topic throw an exception.</summary>
    public MockBroker WithPublishFailure(string topic, Exception ex) { _publishFailures[topic] = ex; return this; }

    /// <summary>Add a latency to every consume call.</summary>
    public MockBroker WithConsumeDelay(TimeSpan delay) { _consumeDelay = delay; return this; }

    /// <summary>Clear all injected failures and delays.</summary>
    public MockBroker Reset()
    {
        _publishFailures.Clear();
        _publishDelay = TimeSpan.Zero;
        _consumeDelay = TimeSpan.Zero;
        return this;
    }

    // ── inspection ───────────────────────────────────────────────────────

    /// <summary>Return all messages published to <paramref name="topic"/>.</summary>
    public IReadOnlyList<BrokerMessage> GetPublished(string topic) =>
        _topics.TryGetValue(topic, out var list) ? list.ToList() : Array.Empty<BrokerMessage>();

    /// <summary>Number of messages published to <paramref name="topic"/>.</summary>
    public int PublishCount(string topic) =>
        _topics.TryGetValue(topic, out var list) ? list.Count : 0;

    /// <summary>Assert that exactly <paramref name="expectedCount"/> messages were published.</summary>
    public void VerifyPublished(string topic, int expectedCount)
    {
        var actual = PublishCount(topic);
        if (actual != expectedCount)
            throw new TestKitAssertionException($"Expected {expectedCount} published to '{topic}', got {actual}.");
    }

    // ── IBrokerAdapter ───────────────────────────────────────────────────

    public Task ConnectAsync(CancellationToken cancellationToken = default) { _connected = true; return Task.CompletedTask; }
    public Task DisconnectAsync(CancellationToken cancellationToken = default) { _connected = false; return Task.CompletedTask; }

    public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default) =>
        Task.FromResult(_topics.ContainsKey(topic));

    public Task EnsureTopicAsync(TopicDescriptor descriptor, CancellationToken cancellationToken = default)
    {
        _topics.GetOrAdd(descriptor.TopicName, _ => new List<BrokerMessage>());
        return Task.CompletedTask;
    }

    public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default)
    {
        _topics.TryRemove(topic, out _);
        return Task.CompletedTask;
    }

    public async Task<PublishResult> PublishAsync(BrokerPublishRequest request, CancellationToken cancellationToken = default)
    {
        if (_publishFailures.TryGetValue(request.Topic, out var ex)) throw ex;
        if (_publishDelay > TimeSpan.Zero) await Task.Delay(_publishDelay, cancellationToken).ConfigureAwait(false);

        var list   = _topics.GetOrAdd(request.Topic, _ => new List<BrokerMessage>());
        var offset = _offsets.AddOrUpdate(request.Topic, 0L, (_, v) => v + 1);

        var msg = new BrokerMessage
        {
            Topic        = request.Topic,
            EventId      = request.EventId ?? Guid.NewGuid().ToString("N"),
            Partition    = 0,
            Offset       = offset,
            PayloadBytes = request.PayloadBytes,
            ContentType  = request.ContentType,
            Headers      = request.Headers
        };
        lock (list) { list.Add(msg); }
        return PublishResult.Ok(msg.EventId);
    }

    public async Task<IReadOnlyList<PublishResult>> PublishBatchAsync(IEnumerable<BrokerPublishRequest> requests, CancellationToken cancellationToken = default)
    {
        var results = new List<PublishResult>();
        foreach (var r in requests)
            results.Add(await PublishAsync(r, cancellationToken).ConfigureAwait(false));
        return results;
    }

    public async IAsyncEnumerable<BrokerMessage> SubscribeAsync(BrokerSubscribeRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (!_topics.TryGetValue(request.Topic, out var list))
            yield break;

        var consumerKey = $"{request.ConsumerGroupId}:{request.Topic}";
        var offsets     = _consumerOffsets.GetOrAdd(consumerKey, _ => new ConcurrentDictionary<string, long>());
        var startOffset = offsets.GetOrAdd("0", 0L);

        if (_consumeDelay > TimeSpan.Zero)
            await Task.Delay(_consumeDelay, cancellationToken).ConfigureAwait(false);

        List<BrokerMessage> snapshot;
        lock (list) { snapshot = list.ToList(); }

        foreach (var msg in snapshot.Where(m => m.Offset >= startOffset))
        {
            if (cancellationToken.IsCancellationRequested) yield break;
            if (request.AutoCommit)
                offsets["0"] = msg.Offset + 1;
            yield return msg;
        }
    }

    public Task AckAsync(BrokerAckRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task NackAsync(BrokerAckRequest request, bool requeue = true, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
