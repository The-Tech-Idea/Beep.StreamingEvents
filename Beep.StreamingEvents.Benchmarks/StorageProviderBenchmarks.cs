using BenchmarkDotNet.Attributes;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Benchmarks;

[MemoryDiagnoser]
[SimpleJob(launchCount: 1, warmupCount: 1, iterationCount: 3)]
public abstract class StorageProviderBenchmarkBase
{
    private static readonly IReadOnlyDictionary<string, string> BenchmarkHeaders = new Dictionary<string, string>
    {
        ["benchmark"] = "storage-provider"
    };

    private string? _dataDirectory;
    private byte[] _payload = Array.Empty<byte>();

    protected IStreamStorageProvider Storage { get; private set; } = default!;
    protected string TopicName => $"benchmark-{ProviderName}";
    protected const int Partition = 0;

    [Params("memory", "file")]
    public string ProviderName { get; set; } = "memory";

    [Params(1024)]
    public int PayloadBytes { get; set; }

    protected void InitializeStorage(int seedCount = 0)
        => InitializeStorageAsync(seedCount).GetAwaiter().GetResult();

    protected void DisposeStorage()
        => DisposeStorageAsync().GetAwaiter().GetResult();

    protected StoredMessage CreateMessage(int sequence)
        => new()
        {
            Key = $"key-{sequence % 32}",
            Value = _payload,
            Headers = BenchmarkHeaders,
            Timestamp = DateTime.UtcNow,
            EventType = "BenchmarkMessage",
            EventId = $"benchmark-{sequence}"
        };

    private async Task InitializeStorageAsync(int seedCount)
    {
        _payload = Enumerable.Repeat((byte)'x', PayloadBytes).ToArray();
        Storage = await CreateProviderAsync();
        await Storage.CreateTopicAsync(TopicName, 1, TopicStorageConfig.Default);

        if (seedCount <= 0)
            return;

        var seedMessages = Enumerable.Range(0, seedCount)
            .Select(CreateMessage)
            .ToArray();
        await Storage.AppendBatchAsync(TopicName, Partition, seedMessages);
    }

    private async Task<IStreamStorageProvider> CreateProviderAsync()
    {
        if (string.Equals(ProviderName, "file", StringComparison.OrdinalIgnoreCase))
        {
            _dataDirectory = Path.Combine(
                Path.GetTempPath(),
                $"beep-storage-bench-{GetType().Name}-{Guid.NewGuid():N}");

            var storage = new FileBasedStorageProvider(
                _dataDirectory,
                maxSegmentBytes: 8_388_608,
                indexIntervalBytes: 4096);

            await storage.InitializeAsync();
            return storage;
        }

        var inMemory = new InMemoryStorageProvider();
        await inMemory.InitializeAsync();
        return inMemory;
    }

    private async Task DisposeStorageAsync()
    {
        if (Storage is not null)
            await Storage.DisposeAsync();

        if (_dataDirectory is not null && Directory.Exists(_dataDirectory))
            Directory.Delete(_dataDirectory, true);
    }
}

public class StorageAppendBenchmarks : StorageProviderBenchmarkBase
{
    private int _sequence;

    [GlobalSetup]
    public void Setup()
    {
        InitializeStorage();
        _sequence = 0;
    }

    [GlobalCleanup]
    public void Cleanup() => DisposeStorage();

    [Benchmark]
    public Task<long> AppendSingleMessageAsync()
        => Storage.AppendAsync(TopicName, Partition, CreateMessage(Interlocked.Increment(ref _sequence)));

    [Benchmark]
    public Task<long> AppendBatchOf32Async()
    {
        var startingSequence = Interlocked.Add(ref _sequence, 32) - 31;
        var messages = Enumerable.Range(startingSequence, 32)
            .Select(CreateMessage)
            .ToArray();
        return Storage.AppendBatchAsync(TopicName, Partition, messages);
    }
}

public class StorageReadBenchmarks : StorageProviderBenchmarkBase
{
    [GlobalSetup]
    public void Setup()
    {
        InitializeStorage(seedCount: 1024);
    }

    [GlobalCleanup]
    public void Cleanup() => DisposeStorage();

    [Benchmark]
    public Task<IReadOnlyList<StoredMessage>> ReadFirst128Async()
        => Storage.ReadAsync(TopicName, Partition, 0, 128);

    [Benchmark]
    public Task<long> GetLatestOffsetAsync()
        => Storage.GetLatestOffsetAsync(TopicName, Partition);
}

public class StorageOffsetBenchmarks : StorageProviderBenchmarkBase
{
    private long _offset;

    [GlobalSetup]
    public void Setup()
    {
        InitializeStorage(seedCount: 32);
        _offset = 31;
    }

    [GlobalCleanup]
    public void Cleanup() => DisposeStorage();

    [Benchmark]
    public Task CommitConsumerOffsetAsync()
        => Storage.CommitOffsetAsync(
            "benchmark-group",
            TopicName,
            Partition,
            Interlocked.Increment(ref _offset));

    [Benchmark]
    public Task<long> GetCommittedOffsetAsync()
        => Storage.GetCommittedOffsetAsync("benchmark-group", TopicName, Partition);
}