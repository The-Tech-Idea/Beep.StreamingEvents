using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class OutboxDispatcherReliabilityRegressionTest
{
    [Fact]
    public async Task Start_TransientFetchFailure_IsLogged_AndLoopRecovers()
    {
        var logger = new TestLogger<OutboxDispatcherService>();
        var store = new ThrowOnceOutboxStore();
        await store.InsertAsync(new OutboxRecord
        {
            OutboxId = "outbox-1",
            Topic = "demo.orders",
            EventId = "evt-1",
            EventType = "demo.order.created",
            IdempotencyKey = "evt-1",
            PartitionKey = "tenant-1",
            PayloadBytes = new byte[] { 1, 2, 3 },
            ContentType = "application/json"
        });

        var broker = new CapturingBrokerAdapter();
        using var dispatcher = new OutboxDispatcherService(
            store,
            broker,
            new JsonEventSerializer(),
            batchSize: 10,
            channelCapacity: 8,
            pollInterval: TimeSpan.FromMilliseconds(20),
            logger: logger);

        dispatcher.Start();

        await WaitForConditionAsync(
            () => Task.FromResult(logger.Entries.Any(entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("Outbox dispatcher poll loop failed", StringComparison.OrdinalIgnoreCase))),
            TimeSpan.FromSeconds(5),
            "outbox dispatcher to log a transient fetch failure");

        await WaitForConditionAsync(
            () => Task.FromResult(store.FetchPendingCore().All(record => string.Equals(record.Status, "Dispatched", StringComparison.OrdinalIgnoreCase))),
            TimeSpan.FromSeconds(5),
            "outbox dispatcher to recover and dispatch the pending record");

        await dispatcher.StopAsync();

        Assert.Single(broker.Published);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("Outbox dispatcher poll loop failed", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task WaitForConditionAsync(Func<Task<bool>> condition, TimeSpan timeout, string description)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            if (await condition().ConfigureAwait(false))
                return;

            await Task.Delay(25).ConfigureAwait(false);
        }

        throw new TimeoutException($"Timed out waiting for {description}.");
    }
}

sealed class ThrowOnceOutboxStore : IOutboxStore
{
    private readonly List<OutboxRecord> _records = new();
    private int _fetchAttempts;

    public Task InsertAsync(OutboxRecord record, CancellationToken cancellationToken = default)
    {
        _records.Add(record);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<OutboxRecord>> FetchPendingAsync(int batchSize, CancellationToken cancellationToken = default)
    {
        if (Interlocked.Increment(ref _fetchAttempts) == 1)
            throw new InvalidOperationException("Injected outbox fetch failure");

        IReadOnlyList<OutboxRecord> pending = _records
            .Where(record => string.Equals(record.Status, "Pending", StringComparison.OrdinalIgnoreCase))
            .Take(batchSize)
            .ToList();

        return Task.FromResult(pending);
    }

    public Task MarkDispatchedAsync(string outboxId, CancellationToken cancellationToken = default)
    {
        var record = _records.First(item => string.Equals(item.OutboxId, outboxId, StringComparison.Ordinal));
        record.Status = "Dispatched";
        record.DispatchedAt = DateTime.UtcNow;
        return Task.CompletedTask;
    }

    public Task MarkFailedAsync(string outboxId, string reason, CancellationToken cancellationToken = default)
    {
        var record = _records.First(item => string.Equals(item.OutboxId, outboxId, StringComparison.Ordinal));
        record.Status = "Failed";
        record.FailureReason = reason;
        record.FailedAt = DateTime.UtcNow;
        record.AttemptCount++;
        return Task.CompletedTask;
    }

    public Task AbandonStaleAsync(TimeSpan maxAge, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public IReadOnlyList<OutboxRecord> FetchPendingCore()
        => _records.ToList();
}

sealed class CapturingBrokerAdapter : IBrokerAdapter
{
    public List<BrokerPublishRequest> Published { get; } = new();

    public string BrokerType => "Test";

    public Task<PublishResult> PublishAsync(BrokerPublishRequest request, CancellationToken cancellationToken = default)
    {
        Published.Add(request);
        return Task.FromResult(PublishResult.Ok(request.EventId ?? Guid.NewGuid().ToString("N")));
    }

    public Task<IReadOnlyList<PublishResult>> PublishBatchAsync(IEnumerable<BrokerPublishRequest> requests, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<PublishResult>>(requests.Select(request => PublishResult.Ok(request.EventId ?? Guid.NewGuid().ToString("N"))).ToList());

    public async IAsyncEnumerable<BrokerMessage> SubscribeAsync(BrokerSubscribeRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        yield break;
    }

    public Task AckAsync(BrokerAckRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task NackAsync(BrokerAckRequest request, bool requeue = true, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task EnsureTopicAsync(TopicDescriptor descriptor, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ConnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DisconnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}