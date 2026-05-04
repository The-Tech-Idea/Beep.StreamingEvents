using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Functions;

/// <summary>
/// Configuration for a deployable stream processing function.
/// Can be loaded from YAML/JSON or created programmatically.
/// </summary>
public sealed class FunctionConfig
{
    /// <summary>Unique function name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Input topic to consume from.</summary>
    public string InputTopic { get; set; } = string.Empty;

    /// <summary>Primary output topic to produce to.</summary>
    public string OutputTopic { get; set; } = string.Empty;

    /// <summary>Dead-letter topic for failed messages. If null, uses default DLQ.</summary>
    public string? DeadLetterTopic { get; set; }

    /// <summary>The type of processing function.</summary>
    public FunctionType Type { get; set; } = FunctionType.Filter;

    /// <summary>
    /// Number of parallel processing tasks.
    /// <para><b>P6-01 G-2:</b> This property is parsed but <b>not yet implemented</b>.
    /// <c>ConsumerLoopAsync</c> always runs a single sequential loop.
    /// Setting a value greater than 1 results in a runtime warning; the extra parallelism is ignored.</para>
    /// </summary>
    public int Parallelism { get; set; } = 1;

    /// <summary>Fully-qualified class name for custom function implementations.</summary>
    public string? ClassName { get; set; }

    /// <summary>
    /// Expression for simple filter/map functions (evaluated at runtime).
    /// Filter: returns bool, e.g. "Amount > 100".
    /// Map: returns transformed object.
    /// <para><b>P6-01 G-8 / P6-02 G-1:</b> This field is stored but <b>no built-in function evaluates it</b>.
    /// Built-in functions use <c>Configure()</c> delegates instead.
    /// A future <c>BeepQLExpressionCompiler</c> is needed to compile this string into a delegate at deploy time.</para>
    /// </summary>
    public string? Expression { get; set; }

    /// <summary>
    /// Key expression for grouping (aggregation/window/join).
    /// <para><b>P6-01 G-8:</b> Stored but not evaluated by any built-in function.
    /// Built-ins receive key extractors via <c>Configure()</c> delegates.</para>
    /// </summary>
    public string? KeyExpression { get; set; }

    /// <summary>Aggregate expression for aggregation/window functions, e.g. "count()", "sum(Amount)".</summary>
    public string? AggregateExpression { get; set; }

    /// <summary>Window configuration (for windowed operations).</summary>
    public WindowConfig? Window { get; set; }

    /// <summary>Join configuration (for join operations).</summary>
    public JoinConfig? Join { get; set; }

    /// <summary>Consumer group name used for this function. Defaults to "func-{Name}".</summary>
    public string? ConsumerGroup { get; set; }

    /// <summary>
    /// Partition to consume from. Defaults to 0 (single-partition consumption).
    /// <para><b>P6-01 G-3:</b> Only one partition is consumed per function instance.
    /// For multi-partition topics, deploy multiple function instances with different partition values,
    /// or use a future fan-out consumer.</para>
    /// </summary>
    public int Partition { get; set; } = 0;

    /// <summary>Maximum retry count before sending to DLQ.</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>Arbitrary key-value properties for function-specific settings.</summary>
    public Dictionary<string, string> Properties { get; set; } = new();
}

/// <summary>Window configuration for windowed aggregate functions.</summary>
public sealed class WindowConfig
{
    /// <summary>Type of window.</summary>
    public WindowType Type { get; set; } = WindowType.Tumbling;

    /// <summary>Window size (duration).</summary>
    public TimeSpan Size { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Slide interval for sliding windows.</summary>
    public TimeSpan? Slide { get; set; }

    /// <summary>Inactivity gap for session windows.</summary>
    public TimeSpan? Gap { get; set; }

    /// <summary>Grace period for late-arriving events before window closure.</summary>
    public TimeSpan? GracePeriod { get; set; }
}

/// <summary>Join configuration for stream-stream or stream-table joins.</summary>
public sealed class JoinConfig
{
    /// <summary>Right-side topic to join with.</summary>
    public string RightTopic { get; set; } = string.Empty;

    /// <summary>Type of join.</summary>
    public JoinType Type { get; set; } = JoinType.Inner;

    /// <summary>Time window for the join (how far apart events can be to match).</summary>
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Key expression for the left side of the join.</summary>
    public string? LeftKeyExpression { get; set; }

    /// <summary>Key expression for the right side of the join.</summary>
    public string? RightKeyExpression { get; set; }
}
