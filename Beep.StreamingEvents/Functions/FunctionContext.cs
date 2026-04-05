using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents.Functions;

/// <summary>
/// Runtime context passed to <see cref="IBeepFunction.InitializeAsync"/>.
/// Provides access to configuration, storage, state, and logging.
/// </summary>
public sealed class FunctionContext
{
    /// <summary>The function's configuration.</summary>
    public FunctionConfig Config { get; }

    /// <summary>Storage provider for reading/writing topics.</summary>
    public IStreamStorageProvider Storage { get; }

    /// <summary>State store for stateful functions.</summary>
    public IFunctionStateStore StateStore { get; }

    /// <summary>Logger scoped to this function instance.</summary>
    public ILogger Logger { get; }

    /// <summary>Cancellation token tied to the function's lifecycle.</summary>
    public CancellationToken CancellationToken { get; }

    public FunctionContext(
        FunctionConfig config,
        IStreamStorageProvider storage,
        IFunctionStateStore stateStore,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        Config = config ?? throw new ArgumentNullException(nameof(config));
        Storage = storage ?? throw new ArgumentNullException(nameof(storage));
        StateStore = stateStore ?? throw new ArgumentNullException(nameof(stateStore));
        Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        CancellationToken = cancellationToken;
    }
}

/// <summary>
/// Pluggable key-value state store for stateful stream functions.
/// Implementations may be in-memory, file-backed, or use the storage provider.
/// </summary>
public interface IFunctionStateStore
{
    /// <summary>Get the current state for a given key, or null if not found.</summary>
    Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Store state for a given key.</summary>
    Task PutAsync(string key, byte[] value, CancellationToken cancellationToken = default);

    /// <summary>Delete state for a given key.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>List all keys with a given prefix.</summary>
    Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default);
}

/// <summary>
/// In-memory implementation of <see cref="IFunctionStateStore"/> for development and testing.
/// </summary>
public sealed class InMemoryFunctionStateStore : IFunctionStateStore
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> _store = new();

    public Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        _store.TryGetValue(key, out var value);
        return Task.FromResult(value);
    }

    public Task PutAsync(string key, byte[] value, CancellationToken cancellationToken = default)
    {
        _store[key] = value;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        _store.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default)
    {
        var result = new List<string>();
        foreach (var k in _store.Keys)
        {
            if (k.StartsWith(prefix, StringComparison.Ordinal))
                result.Add(k);
        }
        return Task.FromResult<IReadOnlyList<string>>(result);
    }
}
