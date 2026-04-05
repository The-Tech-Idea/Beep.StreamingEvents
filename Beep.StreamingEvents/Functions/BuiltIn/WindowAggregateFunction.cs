using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Functions.BuiltIn;

/// <summary>
/// Windowed aggregation function that groups messages into time-based windows
/// and emits aggregated results when windows close.
/// Supports tumbling, sliding, and session windows.
/// <para><b>P6-01 G-7:</b> The in-memory <c>_windows</c> dictionary is <b>not checkpointed</b>.
/// A process restart drops all partially-filled windows silently.</para>
/// <para><b>P6-02 G-6:</b> All windows use <b>processing time</b> (<c>DateTime.UtcNow</c>).
/// There is no event-time extraction, watermark logic, or late-arrival handling.  Replaying
/// historical messages into a windowed function produces incorrect window assignments.</para>
/// </summary>
public sealed class WindowAggregateFunction : BaseFunctionBase, IStatefulFunction
{
    private Func<StoredMessage, string>? _keyExtractor;
    private Func<object?, StoredMessage, object>? _aggregator;
    private Func<string, WindowBounds, object, FunctionOutput>? _resultMapper;

    // In-memory window state: (groupKey, windowStart) → (state, lastActivity)
    private readonly ConcurrentDictionary<(string Key, long WindowStart), WindowState> _windows = new();

    public override string Name => Context?.Config.Name ?? "window-aggregate";
    public override FunctionType Type => FunctionType.Window;

    /// <summary>
    /// Creates a WindowAggregateFunction with compiled delegates.
    /// </summary>
    public WindowAggregateFunction(
        Func<StoredMessage, string>? keyExtractor = null,
        Func<object?, StoredMessage, object>? aggregator = null,
        Func<string, WindowBounds, object, FunctionOutput>? resultMapper = null)
    {
        _keyExtractor = keyExtractor;
        _aggregator = aggregator;
        _resultMapper = resultMapper;
    }

    /// <summary>Sets the key extractor, aggregator, and result mapper at runtime.</summary>
    public void Configure(
        Func<StoredMessage, string> keyExtractor,
        Func<object?, StoredMessage, object> aggregator,
        Func<string, WindowBounds, object, FunctionOutput> resultMapper)
    {
        _keyExtractor = keyExtractor ?? throw new ArgumentNullException(nameof(keyExtractor));
        _aggregator = aggregator ?? throw new ArgumentNullException(nameof(aggregator));
        _resultMapper = resultMapper ?? throw new ArgumentNullException(nameof(resultMapper));
    }

    public Task<(object? NewState, IReadOnlyList<FunctionOutput> Outputs)> ProcessAsync(
        StoredMessage input, object? currentState, CancellationToken ct = default)
    {
        if (_keyExtractor == null || _aggregator == null || _resultMapper == null)
            throw new InvalidOperationException("Window aggregate delegates not configured. Call Configure() first.");

        var windowConfig = Context.Config.Window
            ?? throw new InvalidOperationException("WindowConfig is required for WindowAggregateFunction.");

        var key = _keyExtractor(input);
        var eventTime = input.Timestamp.Ticks;
        var outputs = new List<FunctionOutput>();

        // Determine which window(s) this message belongs to
        var windowStarts = GetWindowStarts(eventTime, windowConfig);

        foreach (var windowStart in windowStarts)
        {
            var windowKey = (key, windowStart);
            var windowState = _windows.GetOrAdd(windowKey, _ => new WindowState());

            lock (windowState)
            {
                windowState.AggregatedValue = _aggregator(windowState.AggregatedValue, input);
                windowState.LastActivity = DateTime.UtcNow;
                windowState.MessageCount++;
            }
        }

        // Check for closed windows and emit results
        var closedWindows = GetClosedWindows(windowConfig);
        foreach (var (closedKey, closedState) in closedWindows)
        {
            if (closedKey.Key == key && closedState.AggregatedValue != null)
            {
                var bounds = new WindowBounds(
                    new DateTime(closedKey.WindowStart, DateTimeKind.Utc),
                    new DateTime(closedKey.WindowStart, DateTimeKind.Utc) + windowConfig.Size);
                outputs.Add(_resultMapper(key, bounds, closedState.AggregatedValue));
            }
        }

        return Task.FromResult<(object?, IReadOnlyList<FunctionOutput>)>((null, outputs));
    }

    /// <summary>
    /// Flushes all open windows and emits their results.
    /// Called when the function is stopped or on a timer.
    /// </summary>
    public IReadOnlyList<FunctionOutput> FlushWindows()
    {
        if (_resultMapper == null) return Array.Empty<FunctionOutput>();

        var outputs = new List<FunctionOutput>();
        var windowConfig = Context.Config.Window;
        if (windowConfig == null) return outputs;

        foreach (var kvp in _windows)
        {
            var (key, windowStart) = kvp.Key;
            var state = kvp.Value;
            if (state.AggregatedValue != null)
            {
                var bounds = new WindowBounds(
                    new DateTime(windowStart, DateTimeKind.Utc),
                    new DateTime(windowStart, DateTimeKind.Utc) + windowConfig.Size);
                outputs.Add(_resultMapper(key, bounds, state.AggregatedValue));
            }
        }

        _windows.Clear();
        return outputs;
    }

    private IReadOnlyList<long> GetWindowStarts(long eventTimeTicks, WindowConfig config)
    {
        var sizeTicks = config.Size.Ticks;
        if (sizeTicks <= 0) return Array.Empty<long>();

        switch (config.Type)
        {
            case WindowType.Tumbling:
                var start = (eventTimeTicks / sizeTicks) * sizeTicks;
                return new[] { start };

            case WindowType.Hopping:
                var slideTicks = config.Slide?.Ticks ?? sizeTicks;
                if (slideTicks <= 0) return Array.Empty<long>();
                var results = new List<long>();
                // Find all windows that contain this event
                var earliest = eventTimeTicks - sizeTicks + slideTicks;
                var windowStart = (earliest / slideTicks) * slideTicks;
                while (windowStart <= eventTimeTicks)
                {
                    if (windowStart + sizeTicks > eventTimeTicks)
                        results.Add(windowStart);
                    windowStart += slideTicks;
                }
                return results;

            case WindowType.Session:
                // For session windows, group by the event itself; the gap logic
                // is handled in FlushWindows / closed-window checking
                return new[] { eventTimeTicks };

            default:
                return Array.Empty<long>();
        }
    }

    private IReadOnlyList<((string Key, long WindowStart), WindowState)> GetClosedWindows(WindowConfig config)
    {
        var now = DateTime.UtcNow;
        var grace = config.GracePeriod ?? TimeSpan.Zero;
        var results = new List<((string, long), WindowState)>();

        foreach (var kvp in _windows)
        {
            bool closed = false;

            if (config.Type == WindowType.Session)
            {
                var gap = config.Gap ?? TimeSpan.FromMinutes(5);
                closed = (now - kvp.Value.LastActivity) > gap + grace;
            }
            else
            {
                var windowEnd = new DateTime(kvp.Key.WindowStart, DateTimeKind.Utc) + config.Size;
                closed = now > windowEnd + grace;
            }

            if (closed)
            {
                results.Add((kvp.Key, kvp.Value));
                _windows.TryRemove(kvp.Key, out _);
            }
        }

        return results;
    }

    private sealed class WindowState
    {
        public object? AggregatedValue;
        public DateTime LastActivity = DateTime.UtcNow;
        public long MessageCount;
    }
}

/// <summary>
/// Represents the time bounds of a window.
/// </summary>
public readonly record struct WindowBounds(DateTime Start, DateTime End);
