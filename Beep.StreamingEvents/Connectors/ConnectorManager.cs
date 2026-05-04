using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Engine;

namespace TheTechIdea.Beep.StreamandEvents.Connectors;

/// <summary>
/// Manages the lifecycle of source and sink connectors:
/// deploy, start, stop, pause, resume, delete, monitor, and auto-restart on failure.
/// </summary>
/// <remarks>
/// <para><b>P7-01 G-2 – No auto-restart from Failed:</b> When a connector's consecutive
/// error count exceeds <c>max.retries</c>, the background pump sets its status to
/// <see cref="ConnectorStatus.Failed"/> and exits.  <see cref="ResumeAsync"/> requires
/// <c>Paused</c> state; callers must use <see cref="RestartAsync"/> to recover a failed connector.</para>
/// <para><b>P7-01 G-3 – Partition routing:</b> Source ingestion hashes record keys across
/// the configured topic partitions. Sink connectors still read partition <c>0</c> only until
/// multi-partition sink fan-out is implemented.</para>
/// <para><b>P7-01 G-4 – TasksMax ignored:</b> <c>ConnectorConfig.TasksMax</c> is persisted
/// in config but the source and sink pumps always run a single background task.</para>
/// <para><b>P7-01 G-5 – No OTel bridge:</b> Connector throughput and error counters are tracked
/// in <c>ConnectorInstance</c> fields (<c>_recordsProcessed</c>, <c>_recordsFailed</c>)
/// but are not emitted as OpenTelemetry metrics.  Use <see cref="GetHealthAsync"/> for polling.</para>
/// </remarks>
public sealed class ConnectorManager : IConnectorManager
{
    private readonly IStreamStorageProvider _storageProvider;
    private readonly ILogger<ConnectorManager> _logger;
    private readonly CancellationTokenSource _cts = new();

    // ── Registry ──────────────────────────────────────────────────────────
    private readonly ConcurrentDictionary<string, Type> _sourceConnectorTypes = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Type> _sinkConnectorTypes = new(StringComparer.OrdinalIgnoreCase);

    // ── Running instances ─────────────────────────────────────────────────
    private readonly ConcurrentDictionary<string, ConnectorInstance> _instances = new(StringComparer.OrdinalIgnoreCase);

    public ConnectorManager(
        IStreamStorageProvider storageProvider,
        ILogger<ConnectorManager> logger = null)
    {
        _storageProvider = storageProvider ?? throw new ArgumentNullException(nameof(storageProvider));
        _logger = logger;
    }

    // ── Connector type registration ───────────────────────────────────────

    /// <summary>Register a source connector type by its short name.</summary>
    public void RegisterSourceConnector<T>(string name) where T : ISourceConnector, new()
        => _sourceConnectorTypes[name] = typeof(T);

    /// <summary>Register a sink connector type by its short name.</summary>
    public void RegisterSinkConnector<T>(string name) where T : ISinkConnector, new()
        => _sinkConnectorTypes[name] = typeof(T);

    /// <summary>Register a connector type discovered via <see cref="ConnectorAttribute"/>.</summary>
    public void RegisterConnectorType(Type type)
    {
        var attr = type.GetCustomAttributes(typeof(ConnectorAttribute), false)
            .OfType<ConnectorAttribute>().FirstOrDefault();
        if (attr is null) return;

        if (attr.Direction.Equals("Source", StringComparison.OrdinalIgnoreCase)
            && typeof(ISourceConnector).IsAssignableFrom(type))
        {
            _sourceConnectorTypes[attr.Name] = type;
            _logger?.LogInformation("Registered source connector: {Name} → {Type}", attr.Name, type.FullName);
        }
        else if (attr.Direction.Equals("Sink", StringComparison.OrdinalIgnoreCase)
            && typeof(ISinkConnector).IsAssignableFrom(type))
        {
            _sinkConnectorTypes[attr.Name] = type;
            _logger?.LogInformation("Registered sink connector: {Name} → {Type}", attr.Name, type.FullName);
        }
    }

    /// <summary>Returns all registered connector type names with descriptions.</summary>
    public IReadOnlyList<(string Name, string Direction, string? Description)> GetRegisteredTypes()
    {
        var list = new List<(string, string, string?)>();
        foreach (var kv in _sourceConnectorTypes)
        {
            var desc = kv.Value.GetCustomAttributes(typeof(ConnectorAttribute), false)
                .OfType<ConnectorAttribute>().FirstOrDefault()?.Description;
            list.Add((kv.Key, "Source", desc));
        }
        foreach (var kv in _sinkConnectorTypes)
        {
            var desc = kv.Value.GetCustomAttributes(typeof(ConnectorAttribute), false)
                .OfType<ConnectorAttribute>().FirstOrDefault()?.Description;
            list.Add((kv.Key, "Sink", desc));
        }
        return list;
    }

    // ── Deploy / create ───────────────────────────────────────────────────

    /// <summary>Deploy and start a new connector instance.</summary>
    public async Task<ConnectorState> DeployAsync(ConnectorConfig config, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (string.IsNullOrWhiteSpace(config.ConnectorName))
            throw new ArgumentException("ConnectorName is required", nameof(config));
        if (string.IsNullOrWhiteSpace(config.ConnectorClass))
            throw new ArgumentException("ConnectorClass is required", nameof(config));
        if (string.IsNullOrWhiteSpace(config.Topic))
            throw new ArgumentException("Topic is required", nameof(config));
        if (_instances.ContainsKey(config.ConnectorName))
            throw new InvalidOperationException($"Connector '{config.ConnectorName}' already exists");

        // Determine if source or sink
        if (_sourceConnectorTypes.TryGetValue(config.ConnectorClass, out var sourceType))
        {
            var connector = (ISourceConnector)Activator.CreateInstance(sourceType);
            await connector.InitializeAsync(config, ct).ConfigureAwait(false);

            var instance = new ConnectorInstance
            {
                Name = config.ConnectorName,
                Direction = "Source",
                Config = config,
                SourceConnector = connector,
            };
            _instances[config.ConnectorName] = instance;
            await StartSourceAsync(instance, ct).ConfigureAwait(false);
            return instance.ToState();
        }

        if (_sinkConnectorTypes.TryGetValue(config.ConnectorClass, out var sinkType))
        {
            var connector = (ISinkConnector)Activator.CreateInstance(sinkType);
            await connector.InitializeAsync(config, ct).ConfigureAwait(false);

            var instance = new ConnectorInstance
            {
                Name = config.ConnectorName,
                Direction = "Sink",
                Config = config,
                SinkConnector = connector,
            };
            _instances[config.ConnectorName] = instance;
            await StartSinkAsync(instance, ct).ConfigureAwait(false);
            return instance.ToState();
        }

        throw new InvalidOperationException(
            $"Unknown connector class '{config.ConnectorClass}'. "
            + $"Available sources: [{string.Join(", ", _sourceConnectorTypes.Keys)}], "
            + $"sinks: [{string.Join(", ", _sinkConnectorTypes.Keys)}]");
    }

    // ── Lifecycle ─────────────────────────────────────────────────────────

    /// <summary>Stop and remove a connector instance.</summary>
    public async Task DeleteAsync(string name, CancellationToken ct = default)
    {
        if (!_instances.TryRemove(name, out var instance))
            throw new KeyNotFoundException($"Connector '{name}' not found");
        await StopInstanceAsync(instance).ConfigureAwait(false);
    }

    /// <summary>Pause a running connector.</summary>
    public async Task PauseAsync(string name, CancellationToken ct = default)
    {
        var instance = GetInstance(name);
        if (instance.Status == ConnectorStatus.Paused) return;
        await StopInstanceAsync(instance).ConfigureAwait(false);
        instance.Status = ConnectorStatus.Paused;
    }

    /// <summary>Resume a paused connector.</summary>
    public async Task ResumeAsync(string name, CancellationToken ct = default)
    {
        var instance = GetInstance(name);
        if (instance.Status != ConnectorStatus.Paused)
            throw new InvalidOperationException($"Connector '{name}' is not paused (status: {instance.Status})");

        if (instance.Direction == "Source")
            await StartSourceAsync(instance, ct).ConfigureAwait(false);
        else
            await StartSinkAsync(instance, ct).ConfigureAwait(false);
    }

    /// <summary>Restart a connector (stop → start).</summary>
    public async Task RestartAsync(string name, CancellationToken ct = default)
    {
        var instance = GetInstance(name);
        await StopInstanceAsync(instance).ConfigureAwait(false);

        if (instance.Direction == "Source")
        {
            if (!_sourceConnectorTypes.TryGetValue(instance.Config.ConnectorClass, out var sourceType))
                throw new InvalidOperationException($"Source connector type '{instance.Config.ConnectorClass}' is not registered.");

            instance.SourceConnector = (ISourceConnector)Activator.CreateInstance(sourceType)!;
            await instance.SourceConnector.InitializeAsync(instance.Config, ct).ConfigureAwait(false);
            await StartSourceAsync(instance, ct).ConfigureAwait(false);
        }
        else
        {
            if (!_sinkConnectorTypes.TryGetValue(instance.Config.ConnectorClass, out var sinkType))
                throw new InvalidOperationException($"Sink connector type '{instance.Config.ConnectorClass}' is not registered.");

            instance.SinkConnector = (ISinkConnector)Activator.CreateInstance(sinkType)!;
            await instance.SinkConnector.InitializeAsync(instance.Config, ct).ConfigureAwait(false);
            await StartSinkAsync(instance, ct).ConfigureAwait(false);
        }
    }

    // ── Queries ───────────────────────────────────────────────────────────

    /// <summary>List all deployed connector states.</summary>
    public IReadOnlyList<ConnectorState> ListConnectors()
        => _instances.Values.Select(i => i.ToState()).ToList();

    /// <summary>Get a single connector's state.</summary>
    public ConnectorState GetConnectorState(string name)
        => GetInstance(name).ToState();

    /// <summary>Returns an aggregated health report across all connector instances.</summary>
    public Task<ConnectorHealthReport> GetHealthAsync(CancellationToken ct = default)
    {
        var entries = _instances.Values.Select(i => new ConnectorHealthEntry(
            i.Name,
            i.Direction,
            i.Status,
            Interlocked.Read(ref i._recordsProcessed),
            Interlocked.Read(ref i._recordsFailed),
            i.ConsecutiveErrors,
            i.LastActivity,
            i.ErrorMessage,
            i.IsDegraded,
            i.LastDiagnosticCode,
            i.LastDiagnosticMessage,
            i.LastDiagnosticAt,
            i.OffsetResumeFallbackCount,
            i.LastAssignedPartition
        )).ToList();

        var report = new ConnectorHealthReport(
            entries.Count,
            entries.Count(e => e.Status == ConnectorStatus.Running),
            entries.Count(e => e.Status == ConnectorStatus.Failed),
            entries.Count(e => e.Status == ConnectorStatus.Paused),
            entries.Count(e => e.IsDegraded),
            entries);

        return Task.FromResult(report);
    }

    // ── Source pump ───────────────────────────────────────────────────────

    private async Task StartSourceAsync(ConnectorInstance instance, CancellationToken ct)
    {
        await instance.SourceConnector.StartAsync(ct).ConfigureAwait(false);
        instance.Status = ConnectorStatus.Running;
        instance.StartedAt = DateTimeOffset.UtcNow;
        instance.Cts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);

        instance.BackgroundTask = Task.Run(async () =>
        {
            var batchSize = instance.Config.GetInt("batch.size", 100);
            var flushInterval = instance.Config.GetTimeSpan("flush.interval.ms", TimeSpan.FromSeconds(5));
            var retryBaseMs = instance.Config.GetInt("retry.base.ms", 1000);
            var maxRetries = instance.Config.GetInt("max.retries", 5);
            var token = instance.Cts.Token;
            var batch = new List<StoredMessage>(batchSize);

            try
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        await foreach (var record in instance.SourceConnector.PollAsync(token))
                        {
                            var msg = new StoredMessage
                            {
                                Key = record.Key,
                                Value = record.Value,
                                Timestamp = record.Timestamp.UtcDateTime,
                                Headers = record.Headers != null
                                    ? new Dictionary<string, string>(record.Headers)
                                    : null,
                            };

                            batch.Add(msg);
                            if (batch.Count >= batchSize)
                            {
                                await FlushSourceBatchAsync(instance, batch, token).ConfigureAwait(false);
                                batch.Clear();
                            }
                        }

                        // After poll ends (source exhausted or paused), flush remaining
                        if (batch.Count > 0)
                        {
                            await FlushSourceBatchAsync(instance, batch, token).ConfigureAwait(false);
                            batch.Clear();
                        }

                        // Wait before next poll cycle
                        await Task.Delay(flushInterval, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref instance._recordsFailed);
                        instance.ErrorMessage = ex.Message;
                        MarkDegraded(instance, "source-poll-retry",
                            $"Source connector '{instance.Name}' poll failed and will retry: {ex.Message}");
                        _logger?.LogWarning(ex, "Source connector {Name} poll error, retrying", instance.Name);

                        // Exponential backoff
                        var delay = retryBaseMs * (int)Math.Pow(2, Math.Min(instance.ConsecutiveErrors, maxRetries));
                        instance.ConsecutiveErrors++;
                        if (instance.ConsecutiveErrors > maxRetries)
                        {
                            instance.Status = ConnectorStatus.Failed;
                            _logger?.LogError("Source connector {Name} exceeded max retries, marking as Failed", instance.Name);
                            return;
                        }
                        await Task.Delay(delay, token).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) { /* graceful shutdown */ }
        }, instance.Cts.Token);
    }

    private async Task FlushSourceBatchAsync(ConnectorInstance instance, List<StoredMessage> batch, CancellationToken ct)
    {
        var topic = instance.Config.Topic;
        var partitionCount = await GetPartitionCountAsync(instance, ct).ConfigureAwait(false);
        var partitionBatches = new Dictionary<int, List<StoredMessage>>();

        foreach (var message in batch)
        {
            var partition = ClusterRouter.ResolvePartition(message.Key, partitionCount);
            instance.LastAssignedPartition = partition;

            if (!partitionBatches.TryGetValue(partition, out var bucket))
            {
                bucket = new List<StoredMessage>();
                partitionBatches[partition] = bucket;
            }

            bucket.Add(message);
        }

        foreach (var partitionBatch in partitionBatches.OrderBy(p => p.Key))
            await _storageProvider.AppendBatchAsync(topic, partitionBatch.Key, partitionBatch.Value, ct).ConfigureAwait(false);

        Interlocked.Add(ref instance._recordsProcessed, batch.Count);
        instance.LastActivity = DateTimeOffset.UtcNow;
        instance.ConsecutiveErrors = 0;
        instance.ErrorMessage = null;
        ClearDegraded(instance);
    }

    // ── Sink pump ─────────────────────────────────────────────────────────

    private async Task StartSinkAsync(ConnectorInstance instance, CancellationToken ct)
    {
        await instance.SinkConnector.StartAsync(ct).ConfigureAwait(false);
        instance.Status = ConnectorStatus.Running;
        instance.StartedAt = DateTimeOffset.UtcNow;
        instance.Cts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);

        instance.BackgroundTask = Task.Run(async () =>
        {
            var batchSize = instance.Config.GetInt("batch.size", 100);
            var pollInterval = instance.Config.GetTimeSpan("poll.interval.ms", TimeSpan.FromSeconds(1));
            var retryBaseMs = instance.Config.GetInt("retry.base.ms", 1000);
            var maxRetries = instance.Config.GetInt("max.retries", 5);
            var token = instance.Cts.Token;
            long currentOffset = 0;
            var partition = 0;
            instance.LastAssignedPartition = partition;

            // Try to resume from last committed offset
            try
            {
                var consumerGroup = $"connector-{instance.Name}";
                currentOffset = await _storageProvider.GetCommittedOffsetAsync(
                    consumerGroup, instance.Config.Topic, partition, ct).ConfigureAwait(false);
                if (currentOffset < 0) currentOffset = 0;
            }
            catch (Exception ex)
            {
                currentOffset = 0;
                instance.OffsetResumeFallbackCount++;
                MarkDegraded(instance, "offset-resume-fallback",
                    $"Sink connector '{instance.Name}' could not load committed offset and resumed from offset 0.");
                _logger?.LogWarning(ex,
                    "Sink connector {Name} could not resume committed offset for topic {Topic} partition {Partition}; starting from offset 0",
                    instance.Name, instance.Config.Topic, partition);
            }

            try
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        var messages = await _storageProvider.ReadAsync(
                            instance.Config.Topic, partition, currentOffset, batchSize, token)
                            .ConfigureAwait(false);

                        if (messages is { Count: > 0 })
                        {
                            var records = new List<ConnectorRecord>(messages.Count);
                            foreach (var msg in messages)
                            {
                                records.Add(new ConnectorRecord
                                {
                                    Key = msg.Key,
                                    Value = msg.Value,
                                    Timestamp = msg.Timestamp,
                                    Headers = msg.Headers != null
                                        ? new Dictionary<string, string>(msg.Headers)
                                        : null,
                                    SourcePartition = partition.ToString(),
                                    SourceOffset = msg.Offset.ToString(),
                                });
                            }

                            await instance.SinkConnector.PutAsync(records, token).ConfigureAwait(false);
                            await instance.SinkConnector.FlushAsync(token).ConfigureAwait(false);

                            currentOffset = messages[messages.Count - 1].Offset + 1;
                            Interlocked.Add(ref instance._recordsProcessed, messages.Count);
                            instance.LastActivity = DateTimeOffset.UtcNow;
                            instance.ConsecutiveErrors = 0;

                            // Commit offset
                            try
                            {
                                var consumerGroup = $"connector-{instance.Name}";
                                await _storageProvider.CommitOffsetAsync(
                                    consumerGroup, instance.Config.Topic, partition, currentOffset, token)
                                    .ConfigureAwait(false);
                                instance.ErrorMessage = null;
                                ClearDegraded(instance);
                            }
                            catch (Exception ex)
                            {
                                MarkDegraded(instance, "offset-commit-failure",
                                    $"Sink connector '{instance.Name}' processed records but failed to commit offset {currentOffset}.");
                                _logger?.LogWarning(ex, "Sink connector {Name} failed to commit offset", instance.Name);
                            }
                        }
                        else
                        {
                            await Task.Delay(pollInterval, token).ConfigureAwait(false);
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref instance._recordsFailed);
                        instance.ErrorMessage = ex.Message;
                        MarkDegraded(instance, "sink-pump-retry",
                            $"Sink connector '{instance.Name}' processing failed and will retry: {ex.Message}");
                        _logger?.LogWarning(ex, "Sink connector {Name} error, retrying", instance.Name);

                        var delay = retryBaseMs * (int)Math.Pow(2, Math.Min(instance.ConsecutiveErrors, maxRetries));
                        instance.ConsecutiveErrors++;
                        if (instance.ConsecutiveErrors > maxRetries)
                        {
                            instance.Status = ConnectorStatus.Failed;
                            _logger?.LogError("Sink connector {Name} exceeded max retries, marking as Failed", instance.Name);
                            return;
                        }
                        await Task.Delay(delay, token).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) { /* graceful shutdown */ }
        }, instance.Cts.Token);
    }

    // ── Helpers ────────────────────────────────────────────────────────────

    private ConnectorInstance GetInstance(string name)
    {
        if (!_instances.TryGetValue(name, out var instance))
            throw new KeyNotFoundException($"Connector '{name}' not found");
        return instance;
    }

    private async Task<int> GetPartitionCountAsync(ConnectorInstance instance, CancellationToken ct)
    {
        if (instance.TopicPartitionCount > 0)
            return instance.TopicPartitionCount;

        var metadata = await _storageProvider.GetTopicMetadataAsync(instance.Config.Topic, ct).ConfigureAwait(false);
        if (metadata is null)
            throw new InvalidOperationException(
                $"Topic '{instance.Config.Topic}' does not exist for connector '{instance.Name}'.");

        instance.TopicPartitionCount = Math.Max(metadata.PartitionCount, 1);
        return instance.TopicPartitionCount;
    }

    private void MarkDegraded(ConnectorInstance instance, string code, string message)
    {
        instance.IsDegraded = true;
        instance.LastDiagnosticCode = code;
        instance.LastDiagnosticMessage = message;
        instance.LastDiagnosticAt = DateTimeOffset.UtcNow;
    }

    private static void ClearDegraded(ConnectorInstance instance)
    {
        instance.IsDegraded = false;
    }

    private async Task StopInstanceAsync(ConnectorInstance instance)
    {
        instance.Cts?.Cancel();

        try
        {
            if (instance.BackgroundTask is not null)
                await instance.BackgroundTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        }
        catch { /* timeout or cancelled — acceptable */ }

        if (instance.SourceConnector is not null)
        {
            await instance.SourceConnector.StopAsync(default).ConfigureAwait(false);
            await instance.SourceConnector.DisposeAsync().ConfigureAwait(false);
        }
        if (instance.SinkConnector is not null)
        {
            await instance.SinkConnector.StopAsync(default).ConfigureAwait(false);
            await instance.SinkConnector.DisposeAsync().ConfigureAwait(false);
        }

        instance.Status = ConnectorStatus.Stopped;
        instance.Cts?.Dispose();
        instance.Cts = null;
        instance.BackgroundTask = null;
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        foreach (var instance in _instances.Values)
        {
            try { await StopInstanceAsync(instance).ConfigureAwait(false); }
            catch (Exception ex) { _logger?.LogWarning(ex, "Error disposing connector {Name}", instance.Name); }
        }
        _instances.Clear();
        _cts.Dispose();
    }

    // ── Internal instance tracking ────────────────────────────────────────

    private sealed class ConnectorInstance
    {
        public string               Name;
        public string               Direction;
        public ConnectorConfig      Config;
        public ConnectorStatus      Status;
        public ISourceConnector     SourceConnector;
        public ISinkConnector       SinkConnector;
        public CancellationTokenSource Cts;
        public Task                 BackgroundTask;
        public DateTimeOffset?      StartedAt;
        public DateTimeOffset?      LastActivity;
        public string               ErrorMessage;
        public int                  ConsecutiveErrors;
        public bool                 IsDegraded;
        public string               LastDiagnosticCode;
        public string               LastDiagnosticMessage;
        public DateTimeOffset?      LastDiagnosticAt;
        public int                  OffsetResumeFallbackCount;
        public int?                 LastAssignedPartition;
        public int                  TopicPartitionCount;
        internal long               _recordsProcessed;
        internal long               _recordsFailed;

        public ConnectorState ToState() => new()
        {
            Name             = Name,
            Type             = Config?.ConnectorClass ?? string.Empty,
            Direction        = Direction,
            Topic            = Config?.Topic ?? string.Empty,
            Status           = Status,
            TaskCount        = Config?.TasksMax ?? 1,
            ErrorMessage     = ErrorMessage,
            LastActivity     = LastActivity,
            RecordsProcessed = Interlocked.Read(ref _recordsProcessed),
            RecordsFailed    = Interlocked.Read(ref _recordsFailed),
            StartedAt        = StartedAt,
            IsDegraded       = IsDegraded,
            LastDiagnosticCode = LastDiagnosticCode,
            LastDiagnosticMessage = LastDiagnosticMessage,
            LastDiagnosticAt = LastDiagnosticAt,
            OffsetResumeFallbackCount = OffsetResumeFallbackCount,
            LastAssignedPartition = LastAssignedPartition,
        };
    }
}
