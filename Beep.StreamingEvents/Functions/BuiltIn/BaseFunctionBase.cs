using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Functions.BuiltIn;

/// <summary>
/// Base class for built-in stream processing functions.
/// Handles lifecycle management (Status transitions, context storage).
/// </summary>
public abstract class BaseFunctionBase : IBeepFunction
{
    protected FunctionContext Context { get; private set; } = null!;

    public abstract string Name { get; }
    public abstract FunctionType Type { get; }
    public FunctionStatus Status { get; protected set; } = FunctionStatus.Stopped;

    public virtual Task InitializeAsync(FunctionContext context, CancellationToken ct = default)
    {
        Context = context ?? throw new ArgumentNullException(nameof(context));
        Status = FunctionStatus.Deploying;
        return Task.CompletedTask;
    }

    public virtual Task StartAsync(CancellationToken ct = default)
    {
        Status = FunctionStatus.Running;
        return Task.CompletedTask;
    }

    public virtual Task StopAsync(CancellationToken ct = default)
    {
        Status = FunctionStatus.Stopped;
        return Task.CompletedTask;
    }

    /// <summary>
    /// Forces status to the given value from outside the base class —
    /// used by <see cref="FunctionManager"/> to mark a function <see cref="FunctionStatus.Failed"/>
    /// when its consumer loop terminates with an unhandled exception.
    /// </summary>
    public void ForceStatus(FunctionStatus status) => Status = status;

    public virtual ValueTask DisposeAsync()
    {
        Status = FunctionStatus.Stopped;
        return ValueTask.CompletedTask;
    }
}
