using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Connectors;

/// <summary>
/// Abstracts connector lifecycle management so consumers depend on the contract
/// rather than the concrete <see cref="ConnectorManager"/>.
/// </summary>
public interface IConnectorManager : IAsyncDisposable
{
    // ── Type registration ────────────────────────────────────────────────
    void RegisterSourceConnector<T>(string name) where T : ISourceConnector, new();
    void RegisterSinkConnector<T>(string name) where T : ISinkConnector, new();
    void RegisterConnectorType(Type type);
    IReadOnlyList<(string Name, string Direction, string? Description)> GetRegisteredTypes();

    // ── Lifecycle ────────────────────────────────────────────────────────
    Task<ConnectorState> DeployAsync(ConnectorConfig config, CancellationToken ct = default);
    Task DeleteAsync(string name, CancellationToken ct = default);
    Task PauseAsync(string name, CancellationToken ct = default);
    Task ResumeAsync(string name, CancellationToken ct = default);
    Task RestartAsync(string name, CancellationToken ct = default);

    // ── Queries ──────────────────────────────────────────────────────────
    IReadOnlyList<ConnectorState> ListConnectors();
    ConnectorState GetConnectorState(string name);

    // ── Health ───────────────────────────────────────────────────────────
    Task<ConnectorHealthReport> GetHealthAsync(CancellationToken ct = default);
}

/// <summary>Aggregated health report across all connector instances.</summary>
public sealed record ConnectorHealthReport(
    int TotalConnectors,
    int RunningConnectors,
    int FailedConnectors,
    int PausedConnectors,
    IReadOnlyList<ConnectorHealthEntry> Entries);

/// <summary>Per-connector health snapshot.</summary>
public sealed record ConnectorHealthEntry(
    string Name,
    string Direction,
    ConnectorStatus Status,
    long RecordsProcessed,
    long RecordsFailed,
    int ConsecutiveErrors,
    DateTimeOffset? LastActivity,
    string? ErrorMessage);
