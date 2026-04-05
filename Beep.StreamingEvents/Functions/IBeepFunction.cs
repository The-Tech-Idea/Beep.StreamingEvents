using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Functions;

// ── Enums ─────────────────────────────────────────────────────────────────────

/// <summary>The type of stream processing function.</summary>
public enum FunctionType
{
    Filter,
    Map,
    FlatMap,
    Aggregate,
    Window,
    Join,
    Custom
}

/// <summary>Lifecycle status of a deployed function.</summary>
public enum FunctionStatus
{
    Deploying,
    Running,
    Paused,
    Failed,
    Stopped
}

// NOTE: WindowType is defined in TheTechIdea.Beep.StreamandEvents (parent namespace)
// with values: Tumbling, Hopping, Session. "Hopping" is equivalent to "Sliding".

/// <summary>Join type for stream-stream or stream-table join.</summary>
public enum JoinType
{
    Inner,
    Left,
    Outer
}

// ── Interfaces ────────────────────────────────────────────────────────────────

/// <summary>
/// Core contract for a deployable stream processing function.
/// A function consumes from an input topic, processes messages, and produces to an output topic.
/// </summary>
public interface IBeepFunction : IAsyncDisposable
{
    /// <summary>Unique function name.</summary>
    string Name { get; }

    /// <summary>The type of processing this function performs.</summary>
    FunctionType Type { get; }

    /// <summary>Current lifecycle status.</summary>
    FunctionStatus Status { get; }

    /// <summary>Initializes the function with its runtime context.</summary>
    Task InitializeAsync(FunctionContext context, CancellationToken ct = default);

    /// <summary>Starts consuming and processing messages.</summary>
    Task StartAsync(CancellationToken ct = default);

    /// <summary>Gracefully stops the function.</summary>
    Task StopAsync(CancellationToken ct = default);
}

/// <summary>
/// A stateless function that transforms each input message into zero or more output messages.
/// No state is maintained between invocations.
/// </summary>
public interface IStatelessFunction : IBeepFunction
{
    /// <summary>Processes a single input message and returns zero or more output messages.</summary>
    Task<IReadOnlyList<FunctionOutput>> ProcessAsync(StoredMessage input, CancellationToken ct = default);
}

/// <summary>
/// A stateful function that maintains state across invocations.
/// State is persisted via the <see cref="FunctionContext.StateStore"/>.
/// </summary>
public interface IStatefulFunction : IBeepFunction
{
    /// <summary>
    /// Processes a single input message with state lookup/update.
    /// Returns the updated state value and zero or more output messages.
    /// </summary>
    Task<(object? NewState, IReadOnlyList<FunctionOutput> Outputs)> ProcessAsync(
        StoredMessage input, object? currentState, CancellationToken ct = default);
}

// ── Output model ──────────────────────────────────────────────────────────────

/// <summary>
/// A single output record produced by a function.
/// </summary>
public sealed class FunctionOutput
{
    /// <summary>Destination topic. If null, uses the function's configured output topic.</summary>
    public string? Topic { get; set; }

    /// <summary>Partition/ordering key for the output message.</summary>
    public string? Key { get; set; }

    /// <summary>Serialized payload bytes.</summary>
    public byte[] Value { get; set; } = Array.Empty<byte>();

    /// <summary>Optional headers to propagate.</summary>
    public Dictionary<string, string> Headers { get; set; } = new();

    /// <summary>Event type for schema dispatch.</summary>
    public string? EventType { get; set; }
}
