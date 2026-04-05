using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents.Functions;

/// <summary>
/// Manages time-based windows across all windowed functions.
/// Handles window creation, eviction, grace periods, and periodic flushing.
/// </summary>
public sealed class WindowManager : IAsyncDisposable
{
    private readonly ILogger<WindowManager> _logger;
    private readonly ConcurrentDictionary<string, WindowedFunctionRegistration> _registrations = new();
    private Timer? _evictionTimer;
    private readonly TimeSpan _evictionInterval;

    public WindowManager(ILogger<WindowManager> logger, TimeSpan? evictionInterval = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _evictionInterval = evictionInterval ?? TimeSpan.FromSeconds(30);
    }

    /// <summary>
    /// Start the periodic eviction timer.
    /// </summary>
    public void Start()
    {
        _evictionTimer = new Timer(
            _ => _ = EvictClosedWindowsAsync(),
            null,
            _evictionInterval,
            _evictionInterval);
        _logger.LogInformation("WindowManager started with eviction interval {Interval}", _evictionInterval);
    }

    /// <summary>
    /// Register a windowed function so the manager can flush and evict its windows.
    /// </summary>
    public void Register(string functionName, WindowConfig config, Func<IReadOnlyList<FunctionOutput>> flushCallback)
    {
        _registrations[functionName] = new WindowedFunctionRegistration
        {
            FunctionName = functionName,
            Config = config,
            FlushCallback = flushCallback,
            RegisteredAt = DateTime.UtcNow
        };
        _logger.LogDebug("Registered windowed function '{Name}' with {Type} window of {Size}",
            functionName, config.Type, config.Size);
    }

    /// <summary>
    /// Unregister a windowed function when it is stopped or removed.
    /// </summary>
    public void Unregister(string functionName)
    {
        _registrations.TryRemove(functionName, out _);
        _logger.LogDebug("Unregistered windowed function '{Name}'", functionName);
    }

    /// <summary>
    /// Flush all windows for a specific function and return the outputs.
    /// </summary>
    public IReadOnlyList<FunctionOutput> FlushFunction(string functionName)
    {
        if (_registrations.TryGetValue(functionName, out var reg))
        {
            return reg.FlushCallback();
        }
        return Array.Empty<FunctionOutput>();
    }

    /// <summary>
    /// Flush all windows for all registered functions.
    /// Returns a map of function name → outputs.
    /// </summary>
    public Dictionary<string, IReadOnlyList<FunctionOutput>> FlushAll()
    {
        var results = new Dictionary<string, IReadOnlyList<FunctionOutput>>();
        foreach (var kvp in _registrations)
        {
            try
            {
                var outputs = kvp.Value.FlushCallback();
                if (outputs.Count > 0)
                    results[kvp.Key] = outputs;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error flushing windows for function '{Name}'", kvp.Key);
            }
        }
        return results;
    }

    /// <summary>
    /// Evicts closed windows (called periodically by the timer).
    /// This triggers the flush callbacks which handle their own eviction.
    /// </summary>
    private Task EvictClosedWindowsAsync()
    {
        foreach (var kvp in _registrations)
        {
            try
            {
                // The flush callback internally checks for closed windows and evicts them
                kvp.Value.FlushCallback();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during window eviction for function '{Name}'", kvp.Key);
            }
        }
        return Task.CompletedTask;
    }

    /// <summary>Returns the names and configs of all registered windowed functions.</summary>
    public IReadOnlyList<(string Name, WindowConfig Config)> GetRegistrations()
    {
        return _registrations.Select(r => (r.Key, r.Value.Config)).ToList();
    }

    public ValueTask DisposeAsync()
    {
        _evictionTimer?.Dispose();
        _evictionTimer = null;
        _registrations.Clear();
        return ValueTask.CompletedTask;
    }

    private sealed class WindowedFunctionRegistration
    {
        public string FunctionName { get; set; } = string.Empty;
        public WindowConfig Config { get; set; } = null!;
        public Func<IReadOnlyList<FunctionOutput>> FlushCallback { get; set; } = null!;
        public DateTime RegisteredAt { get; set; }
    }
}
