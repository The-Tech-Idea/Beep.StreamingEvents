using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Functions.BuiltIn;

/// <summary>
/// Stream-stream join function. Joins messages from two topics within a time window.
/// Left messages come via ProcessAsync; right messages are buffered from the right topic.
/// <para><b>P6-01 G-6:</b> <c>_rightBuffer</c> accumulates all right-side messages
/// indefinitely — there is no TTL or eviction based on the join window.  Long-running
/// join functions will grow memory unbounded for high-cardinality right streams.</para>
/// </summary>
public sealed class StreamJoinFunction : BaseFunctionBase, IStatefulFunction
{
    private Func<StoredMessage, string>? _leftKeyExtractor;
    private Func<StoredMessage, string>? _rightKeyExtractor;
    private Func<StoredMessage, StoredMessage?, FunctionOutput>? _joiner;

    // Buffer for right-side messages: key → sorted list of (timestamp, message)
    private readonly ConcurrentDictionary<string, List<(DateTime Timestamp, StoredMessage Message)>> _rightBuffer = new();
    private readonly object _bufferLock = new();

    public override string Name => Context?.Config.Name ?? "stream-join";
    public override FunctionType Type => FunctionType.Join;

    /// <summary>
    /// Creates a StreamJoinFunction with compiled delegates.
    /// </summary>
    public StreamJoinFunction(
        Func<StoredMessage, string>? leftKeyExtractor = null,
        Func<StoredMessage, string>? rightKeyExtractor = null,
        Func<StoredMessage, StoredMessage?, FunctionOutput>? joiner = null)
    {
        _leftKeyExtractor = leftKeyExtractor;
        _rightKeyExtractor = rightKeyExtractor;
        _joiner = joiner;
    }

    /// <summary>Sets the key extractors and join function at runtime.</summary>
    public void Configure(
        Func<StoredMessage, string> leftKeyExtractor,
        Func<StoredMessage, string> rightKeyExtractor,
        Func<StoredMessage, StoredMessage?, FunctionOutput> joiner)
    {
        _leftKeyExtractor = leftKeyExtractor ?? throw new ArgumentNullException(nameof(leftKeyExtractor));
        _rightKeyExtractor = rightKeyExtractor ?? throw new ArgumentNullException(nameof(rightKeyExtractor));
        _joiner = joiner ?? throw new ArgumentNullException(nameof(joiner));
    }

    /// <summary>
    /// Adds a message from the right topic to the join buffer.
    /// Called by the FunctionManager when consuming from the right topic.
    /// </summary>
    public void AddRightMessage(StoredMessage message)
    {
        if (_rightKeyExtractor == null) return;

        var key = _rightKeyExtractor(message);
        lock (_bufferLock)
        {
            if (!_rightBuffer.TryGetValue(key, out var list))
            {
                list = new List<(DateTime, StoredMessage)>();
                _rightBuffer[key] = list;
            }
            list.Add((message.Timestamp, message));
        }
    }

    public Task<(object? NewState, IReadOnlyList<FunctionOutput> Outputs)> ProcessAsync(
        StoredMessage input, object? currentState, CancellationToken ct = default)
    {
        if (_leftKeyExtractor == null || _joiner == null)
            throw new InvalidOperationException("Join delegates not configured. Call Configure() first.");

        var joinConfig = Context.Config.Join
            ?? throw new InvalidOperationException("JoinConfig is required for StreamJoinFunction.");

        var leftKey = _leftKeyExtractor(input);
        var window = joinConfig.Window;
        var outputs = new List<FunctionOutput>();

        lock (_bufferLock)
        {
            if (_rightBuffer.TryGetValue(leftKey, out var rightMessages))
            {
                // Find matching right messages within the time window
                var matches = rightMessages
                    .Where(r => Math.Abs((r.Timestamp - input.Timestamp).Ticks) <= window.Ticks)
                    .ToList();

                if (matches.Count > 0)
                {
                    foreach (var match in matches)
                    {
                        outputs.Add(_joiner(input, match.Message));
                    }
                }
                else if (joinConfig.Type == JoinType.Left || joinConfig.Type == JoinType.Outer)
                {
                    // Left/outer join: emit with null right side
                    outputs.Add(_joiner(input, null));
                }

                // Evict expired right messages
                var cutoff = DateTime.UtcNow - window - window; // keep 2x window for safety
                rightMessages.RemoveAll(r => r.Timestamp < cutoff);
            }
            else if (joinConfig.Type == JoinType.Left || joinConfig.Type == JoinType.Outer)
            {
                outputs.Add(_joiner(input, null));
            }
        }

        return Task.FromResult<(object?, IReadOnlyList<FunctionOutput>)>((null, outputs));
    }

    /// <summary>Clears the right-side buffer.</summary>
    public override Task StopAsync(CancellationToken ct = default)
    {
        _rightBuffer.Clear();
        return base.StopAsync(ct);
    }
}
