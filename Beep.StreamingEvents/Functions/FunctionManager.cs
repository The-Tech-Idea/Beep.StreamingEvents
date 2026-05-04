using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Functions.BuiltIn;

namespace TheTechIdea.Beep.StreamandEvents.Functions;

/// <summary>
/// Orchestrates the deployment, lifecycle, and execution of stream processing functions.
/// Manages function creation from config, consumer loops, and output routing.
/// <para><b>P6-01 G-4:</b> Function registrations live in an in-memory dictionary only.
/// They are not persisted across process restarts.</para>
/// <para><b>P6-01 G-5:</b> <c>ConsumerLoopAsync</c> reads directly from
/// <see cref="IStreamStorageProvider"/> — it does <b>not</b> pass messages through the
/// <c>ConsumerInterceptorChain</c>.  Encrypted, claim-check, or tenant-stamped payloads
/// will arrive as raw bytes to the function.</para>
/// </summary>
public sealed class FunctionManager : IFunctionManager
{
    private readonly IStreamStorageProvider _storage;
    private readonly IFunctionStateStore _stateStore;
    private readonly WindowManager _windowManager;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<FunctionManager> _logger;

    private readonly ConcurrentDictionary<string, FunctionRegistration> _functions = new();
    private readonly CancellationTokenSource _cts = new();
    private int _disposeState;

    public FunctionManager(
        IStreamStorageProvider storage,
        IFunctionStateStore stateStore,
        WindowManager windowManager,
        ILoggerFactory loggerFactory)
    {
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        _stateStore = stateStore ?? throw new ArgumentNullException(nameof(stateStore));
        _windowManager = windowManager ?? throw new ArgumentNullException(nameof(windowManager));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _logger = loggerFactory.CreateLogger<FunctionManager>();
    }

    /// <summary>
    /// Deploys and starts a function from a <see cref="FunctionConfig"/>.
    /// Creates the appropriate built-in function instance or loads a custom class.
    /// </summary>
    public async Task<FunctionDeployResult> DeployAsync(FunctionConfig config, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(config.Name))
            return new FunctionDeployResult(false, "Function name is required.");

        if (_functions.ContainsKey(config.Name))
            return new FunctionDeployResult(false, $"Function '{config.Name}' is already deployed.");

        if (string.IsNullOrWhiteSpace(config.InputTopic))
            return new FunctionDeployResult(false, "InputTopic is required.");

        // P6-01 G-2: warn when Parallelism > 1 (not yet implemented — always runs single-threaded)
        if (config.Parallelism > 1)
            _logger.LogWarning(
                "Function '{Name}' requests Parallelism={Parallelism} but only single-threaded consumption is supported; the setting is ignored",
                config.Name, config.Parallelism);

        IBeepFunction function;
        try
        {
            function = CreateFunction(config);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create function '{Name}'", config.Name);
            return new FunctionDeployResult(false, $"Failed to create function: {ex.Message}");
        }

        var functionLogger = _loggerFactory.CreateLogger($"Function.{config.Name}");
        var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, ct);
        var context = new FunctionContext(config, _storage, _stateStore, functionLogger, linkedCts.Token);

        try
        {
            await function.InitializeAsync(context, linkedCts.Token);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize function '{Name}'", config.Name);
            return new FunctionDeployResult(false, $"Initialization failed: {ex.Message}");
        }

        var reg = new FunctionRegistration
        {
            Config = config,
            Function = function,
            Context = context,
            CancellationSource = linkedCts,
            DeployedAt = DateTime.UtcNow
        };

        _functions[config.Name] = reg;

        // Register windowed functions with the WindowManager
        if (config.Type == FunctionType.Window && config.Window != null
            && function is WindowAggregateFunction waf)
        {
            _windowManager.Register(config.Name, config.Window, waf.FlushWindows);
        }

        _logger.LogInformation("Deployed function '{Name}' ({Type})", config.Name, config.Type);
        return new FunctionDeployResult(true, $"Function '{config.Name}' deployed.");
    }

    /// <summary>Starts the consumer loop for a deployed function.</summary>
    public async Task<bool> StartAsync(string functionName, CancellationToken ct = default)
    {
        if (!_functions.TryGetValue(functionName, out var reg))
            return false;

        if (reg.Function.Status == FunctionStatus.Running)
            return true;

        await reg.Function.StartAsync(ct);

        // Start the consumer loop as a background task
        reg.ConsumerTask = Task.Run(() => ConsumerLoopAsync(reg), reg.CancellationSource.Token);

        _logger.LogInformation("Started function '{Name}'", functionName);
        return true;
    }

    /// <summary>Stops a running function.</summary>
    public async Task<bool> StopAsync(string functionName, CancellationToken ct = default)
    {
        if (!_functions.TryGetValue(functionName, out var reg))
            return false;

        reg.CancellationSource.Cancel();
        await reg.Function.StopAsync(ct);

        _windowManager.Unregister(functionName);

        // Wait for consumer to finish
        if (reg.ConsumerTask != null)
        {
            try { await reg.ConsumerTask; } catch (OperationCanceledException) { }
        }

        _logger.LogInformation("Stopped function '{Name}'", functionName);
        return true;
    }

    /// <summary>Pauses a running function (stops consuming but keeps state).</summary>
    public async Task<bool> PauseAsync(string functionName, CancellationToken ct = default)
    {
        if (!_functions.TryGetValue(functionName, out var reg))
            return false;

        reg.CancellationSource.Cancel();
        if (reg.ConsumerTask != null)
        {
            try { await reg.ConsumerTask; } catch (OperationCanceledException) { }
        }

        // Reset CTS for future resume
        var newCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
        reg.CancellationSource = newCts;
        reg.Context = new FunctionContext(reg.Config, _storage, _stateStore, reg.Context.Logger, newCts.Token);

        _logger.LogInformation("Paused function '{Name}'", functionName);
        return true;
    }

    /// <summary>Resumes a paused function.</summary>
    public async Task<bool> ResumeAsync(string functionName, CancellationToken ct = default)
    {
        return await StartAsync(functionName, ct);
    }

    /// <summary>Removes a function entirely (stops it first if running).</summary>
    public async Task<bool> DeleteAsync(string functionName, CancellationToken ct = default)
    {
        if (!_functions.TryRemove(functionName, out var reg))
            return false;

        if (reg.Function.Status == FunctionStatus.Running)
        {
            reg.CancellationSource.Cancel();
            if (reg.ConsumerTask != null)
            {
                try { await reg.ConsumerTask; } catch (OperationCanceledException) { }
            }
        }

        _windowManager.Unregister(functionName);
        await reg.Function.DisposeAsync();

        _logger.LogInformation("Deleted function '{Name}'", functionName);
        return true;
    }

    /// <summary>Gets the status of a specific function.</summary>
    public FunctionStatusInfo? GetStatus(string functionName)
    {
        if (!_functions.TryGetValue(functionName, out var reg))
            return null;

        return new FunctionStatusInfo
        {
            Name = reg.Config.Name,
            Type = reg.Config.Type,
            Status = reg.Function.Status,
            InputTopic = reg.Config.InputTopic,
            OutputTopic = reg.Config.OutputTopic,
            Parallelism = reg.Config.Parallelism,
            DeployedAt = reg.DeployedAt,
            MessagesProcessed = reg.MessagesProcessed,
            ErrorCount = reg.ErrorCount,
            LastError = reg.LastError
        };
    }

    /// <summary>Lists all deployed functions.</summary>
    public IReadOnlyList<FunctionStatusInfo> ListAll()
    {
        return _functions.Values.Select(reg => new FunctionStatusInfo
        {
            Name = reg.Config.Name,
            Type = reg.Config.Type,
            Status = reg.Function.Status,
            InputTopic = reg.Config.InputTopic,
            OutputTopic = reg.Config.OutputTopic,
            Parallelism = reg.Config.Parallelism,
            DeployedAt = reg.DeployedAt,
            MessagesProcessed = reg.MessagesProcessed,
            ErrorCount = reg.ErrorCount,
            LastError = reg.LastError
        }).ToList();
    }

    // ── Consumer loop ────────────────────────────────────────────────────────

    private async Task ConsumerLoopAsync(FunctionRegistration reg)
    {
        var config = reg.Config;
        var consumerGroup = config.ConsumerGroup ?? $"func-{config.Name}";
        var ct = reg.CancellationSource.Token;
        const int batchSize = 100;
        var partition = config.Partition;

        try
        {
            // Get committed offset to resume from
            var offset = await _storage.GetCommittedOffsetAsync(consumerGroup, config.InputTopic, partition, ct);
            if (offset < 0) offset = 0;
            else offset++; // start after last committed

            while (!ct.IsCancellationRequested)
            {
                var messages = await _storage.ReadAsync(config.InputTopic, partition, offset, batchSize, ct);
                if (messages.Count == 0)
                {
                    // No new messages — poll with backoff
                    await Task.Delay(100, ct);
                    continue;
                }

                int consecutiveErrors = 0;
                const int MaxConsecutiveErrors = 3;

                foreach (var msg in messages)
                {
                    if (ct.IsCancellationRequested) break;

                    try
                    {
                        var outputs = await ProcessMessageAsync(reg, msg, ct);
                        await EmitOutputsAsync(reg, outputs, ct);
                        reg.MessagesProcessed++;
                        consecutiveErrors = 0;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        reg.ErrorCount++;
                        reg.LastError = ex.Message;
                        consecutiveErrors++;
                        _logger.LogError(ex, "Error processing message at offset {Offset} in function '{Name}'",
                            msg.Offset, config.Name);

                        // Route to DLQ if configured
                        if (!string.IsNullOrEmpty(config.DeadLetterTopic))
                        {
                            try
                            {
                                var dlqMsg = new StoredMessage
                                {
                                    Key = msg.Key,
                                    Value = msg.Value,
                                    Headers = new Dictionary<string, string>(msg.Headers)
                                    {
                                        ["x-dlq-error"] = ex.Message,
                                        ["x-dlq-function"] = config.Name,
                                        ["x-dlq-original-topic"] = config.InputTopic
                                    },
                                    EventType = msg.EventType,
                                    EventId = msg.EventId,
                                    Timestamp = msg.Timestamp
                                };
                                await _storage.AppendAsync(config.DeadLetterTopic, partition, dlqMsg, ct);
                            }
                            catch (Exception dlqEx)
                            {
                                _logger.LogError(dlqEx, "Failed to route to DLQ for function '{Name}'", config.Name);
                            }
                        }
                    }

                    offset = msg.Offset + 1;

                    // P6-01 G-1: transition to Failed after N consecutive per-message errors
                    if (consecutiveErrors >= MaxConsecutiveErrors)
                    {
                        _logger.LogError(
                            "{ConsecutiveErrors} consecutive errors in function '{Name}' — marking as Failed",
                            consecutiveErrors, config.Name);
                        if (reg.Function is BuiltIn.BaseFunctionBase bfbInner)
                            bfbInner.ForceStatus(FunctionStatus.Failed);
                        break;
                    }
                }

                // If marked Failed inside the batch loop, stop consuming
                if (reg.Function.Status == FunctionStatus.Failed)
                    break;

                // Commit offset after batch
                await _storage.CommitOffsetAsync(consumerGroup, config.InputTopic, partition, offset - 1, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
        catch (Exception ex)
        {
            reg.ErrorCount++;
            reg.LastError = ex.Message;
            _logger.LogError(ex, "Consumer loop failed for function '{Name}'", config.Name);
            // FN-1: mark function dead so GetStatus / ListAll surface the failure
            if (reg.Function is BuiltIn.BaseFunctionBase bfb)
                bfb.ForceStatus(FunctionStatus.Failed);
        }
    }

    private async Task<IReadOnlyList<FunctionOutput>> ProcessMessageAsync(
        FunctionRegistration reg, StoredMessage msg, CancellationToken ct)
    {
        if (reg.Function is IStatelessFunction stateless)
        {
            return await stateless.ProcessAsync(msg, ct);
        }

        if (reg.Function is IStatefulFunction stateful)
        {
            // Load current state
            var stateKey = $"state:{reg.Config.Name}:{msg.Key ?? "_global"}";
            var stateBytes = await _stateStore.GetAsync(stateKey, ct);
            object? currentState = stateBytes != null
                ? System.Text.Json.JsonSerializer.Deserialize<object>(stateBytes)
                : null;

            var (newState, outputs) = await stateful.ProcessAsync(msg, currentState, ct);

            // Persist new state
            if (newState != null)
            {
                var newStateBytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(newState);
                await _stateStore.PutAsync(stateKey, newStateBytes, ct);
            }

            return outputs;
        }

        return Array.Empty<FunctionOutput>();
    }

    private async Task EmitOutputsAsync(
        FunctionRegistration reg, IReadOnlyList<FunctionOutput> outputs, CancellationToken ct)
    {
        if (outputs.Count == 0) return;

        foreach (var output in outputs)
        {
            var targetTopic = output.Topic ?? reg.Config.OutputTopic;
            if (string.IsNullOrEmpty(targetTopic)) continue;

            var stored = new StoredMessage
            {
                Key = output.Key ?? string.Empty,
                Value = output.Value,
                Headers = new Dictionary<string, string>(output.Headers),
                EventType = output.EventType ?? string.Empty,
                EventId = Guid.NewGuid().ToString(),
                Timestamp = DateTime.UtcNow
            };

            await _storage.AppendAsync(targetTopic, 0, stored, ct);
        }
    }

    // ── Factory ────────────────────────────────────────────────────────────

    private static IBeepFunction CreateFunction(FunctionConfig config)
    {
        if (!string.IsNullOrEmpty(config.ClassName))
        {
            var type = Type.GetType(config.ClassName)
                ?? throw new InvalidOperationException($"Could not load type '{config.ClassName}'.");
            return (IBeepFunction)(Activator.CreateInstance(type)
                ?? throw new InvalidOperationException($"Could not instantiate type '{config.ClassName}'."));
        }

        return config.Type switch
        {
            FunctionType.Filter    => new FilterFunction(),
            FunctionType.Map       => new MapFunction(),
            FunctionType.FlatMap   => new FlatMapFunction(),
            FunctionType.Aggregate => new AggregateFunction(),
            FunctionType.Window    => new WindowAggregateFunction(),
            FunctionType.Join      => new StreamJoinFunction(),
            _ => throw new NotSupportedException($"Function type '{config.Type}' requires a ClassName in the config.")
        };
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeState, 1) != 0)
            return;

        _cts.Cancel();
        foreach (var reg in _functions.Values)
        {
            try
            {
                await reg.Function.StopAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Failed to stop function '{Name}' during manager shutdown",
                    reg.Config.Name);
            }

            try
            {
                await reg.Function.DisposeAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Failed to dispose function '{Name}' during manager shutdown",
                    reg.Config.Name);
            }
        }
        _functions.Clear();
        _cts.Dispose();
    }

    // ── Internal types ────────────────────────────────────────────────────

    private sealed class FunctionRegistration
    {
        public FunctionConfig Config { get; set; } = null!;
        public IBeepFunction Function { get; set; } = null!;
        public FunctionContext Context { get; set; } = null!;
        public CancellationTokenSource CancellationSource { get; set; } = null!;
        public Task? ConsumerTask { get; set; }
        public DateTime DeployedAt { get; set; }
        public long MessagesProcessed;
        public long ErrorCount;
        public string? LastError;
    }
}

/// <summary>Result of a function deployment attempt.</summary>
public sealed record FunctionDeployResult(bool Success, string Message);

/// <summary>Status information for a deployed function.</summary>
public sealed class FunctionStatusInfo
{
    public string Name { get; set; } = string.Empty;
    public FunctionType Type { get; set; }
    public FunctionStatus Status { get; set; }
    public string InputTopic { get; set; } = string.Empty;
    public string OutputTopic { get; set; } = string.Empty;
    public int Parallelism { get; set; }
    public DateTime DeployedAt { get; set; }
    public long MessagesProcessed { get; set; }
    public long ErrorCount { get; set; }
    public string? LastError { get; set; }
}
