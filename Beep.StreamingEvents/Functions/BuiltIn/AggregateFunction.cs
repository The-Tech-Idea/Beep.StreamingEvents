using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Functions.BuiltIn;

/// <summary>
/// Running aggregation function that maintains state per key.
/// Groups messages by a key expression and applies an aggregation function.
/// State is persisted via <see cref="IFunctionStateStore"/>.
/// </summary>
public sealed class AggregateFunction : BaseFunctionBase, IStatefulFunction
{
    private Func<StoredMessage, string>? _keyExtractor;
    private Func<object?, StoredMessage, object>? _aggregator;
    private Func<string, object, FunctionOutput>? _resultMapper;

    public override string Name => Context?.Config.Name ?? "aggregate";
    public override FunctionType Type => FunctionType.Aggregate;

    /// <summary>
    /// Creates an AggregateFunction with compiled delegates.
    /// </summary>
    /// <param name="keyExtractor">Extracts a grouping key from the input message.</param>
    /// <param name="aggregator">Takes current state (or null for first message) and a message, returns new state.</param>
    /// <param name="resultMapper">Converts (key, aggregatedState) into an output message.</param>
    public AggregateFunction(
        Func<StoredMessage, string>? keyExtractor = null,
        Func<object?, StoredMessage, object>? aggregator = null,
        Func<string, object, FunctionOutput>? resultMapper = null)
    {
        _keyExtractor = keyExtractor;
        _aggregator = aggregator;
        _resultMapper = resultMapper;
    }

    /// <summary>Sets the key extractor, aggregator, and result mapper at runtime.</summary>
    public void Configure(
        Func<StoredMessage, string> keyExtractor,
        Func<object?, StoredMessage, object> aggregator,
        Func<string, object, FunctionOutput> resultMapper)
    {
        _keyExtractor = keyExtractor ?? throw new ArgumentNullException(nameof(keyExtractor));
        _aggregator = aggregator ?? throw new ArgumentNullException(nameof(aggregator));
        _resultMapper = resultMapper ?? throw new ArgumentNullException(nameof(resultMapper));
    }

    public async Task<(object? NewState, IReadOnlyList<FunctionOutput> Outputs)> ProcessAsync(
        StoredMessage input, object? currentState, CancellationToken ct = default)
    {
        if (_keyExtractor == null || _aggregator == null || _resultMapper == null)
            throw new InvalidOperationException("Aggregate delegates not configured. Call Configure() first.");

        var key = _keyExtractor(input);
        var newState = _aggregator(currentState, input);

        // Persist state
        var stateBytes = JsonSerializer.SerializeToUtf8Bytes(newState);
        await Context.StateStore.PutAsync($"agg:{Context.Config.Name}:{key}", stateBytes, ct);

        var output = _resultMapper(key, newState);
        return (newState, new[] { output });
    }
}
