using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Connectors;

/// <summary>
/// Receives records from a Beep topic and writes them to an external system.
/// Implementations are managed by <see cref="ConnectorManager"/>.
/// </summary>
public interface ISinkConnector : IAsyncDisposable
{
    /// <summary>Unique instance name for this connector deployment.</summary>
    string Name { get; }

    /// <summary>Connector type identifier (e.g. "HttpWebhookSink", "FileSystemSink").</summary>
    string Type { get; }

    /// <summary>Current lifecycle status.</summary>
    ConnectorStatus Status { get; }

    /// <summary>Initialize the connector with its configuration. Called once before <see cref="StartAsync"/>.</summary>
    Task InitializeAsync(ConnectorConfig config, CancellationToken ct = default);

    /// <summary>Start the connector.</summary>
    Task StartAsync(CancellationToken ct = default);

    /// <summary>Gracefully stop the connector.</summary>
    Task StopAsync(CancellationToken ct = default);

    /// <summary>Write a batch of records to the external system.</summary>
    Task PutAsync(IReadOnlyList<ConnectorRecord> records, CancellationToken ct = default);

    /// <summary>Flush any buffered data to the external system.</summary>
    Task FlushAsync(CancellationToken ct = default);
}
