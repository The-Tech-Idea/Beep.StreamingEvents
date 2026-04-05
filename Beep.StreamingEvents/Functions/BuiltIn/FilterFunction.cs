using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Functions.BuiltIn;

/// <summary>
/// Drops messages that do not match a predicate.
/// Messages that pass the filter are forwarded unchanged to the output topic.
/// </summary>
public sealed class FilterFunction : BaseFunctionBase, IStatelessFunction
{
    private Func<StoredMessage, bool>? _predicate;

    public override string Name => Context?.Config.Name ?? "filter";
    public override FunctionType Type => FunctionType.Filter;

    /// <summary>
    /// Creates a FilterFunction with a compiled predicate.
    /// If null, the expression from <see cref="FunctionConfig.Expression"/> will be used once an evaluator is available.
    /// </summary>
    public FilterFunction(Func<StoredMessage, bool>? predicate = null)
    {
        _predicate = predicate;
    }

    /// <summary>Sets or replaces the filter predicate at runtime.</summary>
    public void SetPredicate(Func<StoredMessage, bool> predicate)
    {
        _predicate = predicate ?? throw new ArgumentNullException(nameof(predicate));
    }

    public Task<IReadOnlyList<FunctionOutput>> ProcessAsync(StoredMessage input, CancellationToken ct = default)
    {
        if (_predicate == null)
            throw new InvalidOperationException("Filter predicate not configured. Set a predicate or provide an Expression in FunctionConfig.");

        if (_predicate(input))
        {
            var output = new FunctionOutput
            {
                Key = input.Key,
                Value = input.Value,
                Headers = new Dictionary<string, string>(input.Headers),
                EventType = input.EventType
            };
            return Task.FromResult<IReadOnlyList<FunctionOutput>>(new[] { output });
        }

        return Task.FromResult<IReadOnlyList<FunctionOutput>>(Array.Empty<FunctionOutput>());
    }
}
