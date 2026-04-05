using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Functions.BuiltIn;

/// <summary>
/// Transforms each input message into exactly one output message (1:1 mapping).
/// </summary>
public sealed class MapFunction : BaseFunctionBase, IStatelessFunction
{
    private Func<StoredMessage, FunctionOutput>? _mapper;

    public override string Name => Context?.Config.Name ?? "map";
    public override FunctionType Type => FunctionType.Map;

    /// <summary>
    /// Creates a MapFunction with a compiled mapper delegate.
    /// </summary>
    public MapFunction(Func<StoredMessage, FunctionOutput>? mapper = null)
    {
        _mapper = mapper;
    }

    /// <summary>Sets or replaces the map delegate at runtime.</summary>
    public void SetMapper(Func<StoredMessage, FunctionOutput> mapper)
    {
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
    }

    public Task<IReadOnlyList<FunctionOutput>> ProcessAsync(StoredMessage input, CancellationToken ct = default)
    {
        if (_mapper == null)
            throw new InvalidOperationException("Map delegate not configured. Set a mapper or provide an Expression in FunctionConfig.");

        var output = _mapper(input);
        return Task.FromResult<IReadOnlyList<FunctionOutput>>(new[] { output });
    }
}
