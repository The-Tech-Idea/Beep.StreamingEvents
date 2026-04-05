using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents;

/// <summary>
/// Narrow coordinator contract used by node and cluster composition.
/// Keeps host/runtime wiring independent from the concrete <see cref="EventStreamingCoordinator"/> type.
/// </summary>
public interface IStreamNodeCoordinator : IStreamEndpoint, IStreamRuntimeReadModel, IDisposable
{
    /// <summary>Start the coordinator runtime.</summary>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>Stop the coordinator runtime.</summary>
    Task StopAsync(CancellationToken cancellationToken = default);
}