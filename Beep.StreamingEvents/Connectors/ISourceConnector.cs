using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Connectors;

/// <summary>
/// Pulls data from an external system and yields records to be published to a Beep topic.
/// Implementations are managed by <see cref="ConnectorManager"/>.
/// </summary>
public interface ISourceConnector : IAsyncDisposable
{
    /// <summary>Unique instance name for this connector deployment.</summary>
    string Name { get; }

    /// <summary>Connector type identifier (e.g. "HttpPollSource", "FileSystemSource").</summary>
    string Type { get; }

    /// <summary>Current lifecycle status.</summary>
    ConnectorStatus Status { get; }

    /// <summary>Initialize the connector with its configuration. Called once before <see cref="StartAsync"/>.</summary>
    Task InitializeAsync(ConnectorConfig config, CancellationToken ct = default);

    /// <summary>Start the connector. After this, <see cref="PollAsync"/> may be called.</summary>
    Task StartAsync(CancellationToken ct = default);

    /// <summary>Gracefully stop the connector.</summary>
    Task StopAsync(CancellationToken ct = default);

    /// <summary>
    /// Yields records pulled from the external system.
    /// The <see cref="ConnectorManager"/> calls this in a loop.
    /// </summary>
    IAsyncEnumerable<ConnectorRecord> PollAsync([EnumeratorCancellation] CancellationToken ct = default);
}
