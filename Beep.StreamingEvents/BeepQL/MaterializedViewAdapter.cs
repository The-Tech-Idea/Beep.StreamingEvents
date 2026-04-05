// ───────────────────────────────────────────────────────────────
//  Materialized View Adapter — non-generic adapter so the query
//  executor interface can work with any materialized view.
// ───────────────────────────────────────────────────────────────

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.BeepQL;

/// <summary>
/// Non-generic adapter around <see cref="IMaterializedView{TKey, TValue}"/>
/// so the query executor can work with any materialized view.
/// </summary>
public interface IMaterializedViewAdapter
{
    IAsyncEnumerable<KeyValuePair<object, object>> GetAllAsync(CancellationToken ct);
    Task<object?> GetAsync(object key, CancellationToken ct);
    Task<long> CountAsync(CancellationToken ct);
}

/// <summary>
/// Wraps a typed <see cref="IMaterializedView{TKey, TValue}"/> for use by the query executor.
/// </summary>
public sealed class MaterializedViewAdapter<TKey, TValue> : IMaterializedViewAdapter
    where TKey : notnull
{
    private readonly IMaterializedView<TKey, TValue> _inner;

    public MaterializedViewAdapter(IMaterializedView<TKey, TValue> inner)
        => _inner = inner ?? throw new System.ArgumentNullException(nameof(inner));

    public async IAsyncEnumerable<KeyValuePair<object, object>> GetAllAsync(
        [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var kvp in _inner.GetAllAsync(ct).ConfigureAwait(false))
            yield return new KeyValuePair<object, object>(kvp.Key!, kvp.Value!);
    }

    public async Task<object?> GetAsync(object key, CancellationToken ct)
    {
        if (key is TKey typedKey)
            return await _inner.GetAsync(typedKey, ct).ConfigureAwait(false);
        return null;
    }

    public Task<long> CountAsync(CancellationToken ct) => _inner.CountAsync(ct);
}
