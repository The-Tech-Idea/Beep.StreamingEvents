using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Functions.BuiltIn;

/// <summary>
/// Transforms each input message into zero or more output messages (1:N mapping).
/// </summary>
public sealed class FlatMapFunction : BaseFunctionBase, IStatelessFunction
{
    private Func<StoredMessage, IReadOnlyList<FunctionOutput>>? _flatMapper;

    public override string Name => Context?.Config.Name ?? "flatmap";
    public override FunctionType Type => FunctionType.FlatMap;

    /// <summary>
    /// Creates a FlatMapFunction with a compiled flat-map delegate.
    /// </summary>
    public FlatMapFunction(Func<StoredMessage, IReadOnlyList<FunctionOutput>>? flatMapper = null)
    {
        _flatMapper = flatMapper;
    }

    /// <summary>Sets or replaces the flat-map delegate at runtime.</summary>
    public void SetFlatMapper(Func<StoredMessage, IReadOnlyList<FunctionOutput>> flatMapper)
    {
        _flatMapper = flatMapper ?? throw new ArgumentNullException(nameof(flatMapper));
    }

    public Task<IReadOnlyList<FunctionOutput>> ProcessAsync(StoredMessage input, CancellationToken ct = default)
    {
        if (_flatMapper == null)
            throw new InvalidOperationException("FlatMap delegate not configured.");

        return Task.FromResult(_flatMapper(input));
    }
}
