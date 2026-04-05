using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Services;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents;

/// <summary>
/// <see cref="IHostedService"/> that keeps the node alive while the <see cref="IHost"/> is running.
/// Logs startup / shutdown messages and disposes the node cleanly on stop.
/// </summary>
public sealed class NodeDaemonService : IHostedService, IAsyncDisposable
{
    private readonly IBeepStreamNode _node;
    private readonly ILogger<NodeDaemonService> _logger;
    private readonly ITierMigrationService? _tierMigrationService;
    private CancellationTokenSource? _tierMigrationCts;
    private Task? _tierMigrationTask;

    public NodeDaemonService(
        IBeepStreamNode node,
        ILogger<NodeDaemonService> logger,
        IEnumerable<ITierMigrationService>? tierMigrationServices = null)
    {
        _node   = node;
        _logger = logger;
        _tierMigrationService = tierMigrationServices?.FirstOrDefault();
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Beep streaming node is running.");

        if (_tierMigrationService is not null)
        {
            _tierMigrationCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _tierMigrationTask = _tierMigrationService.RunAsync(_tierMigrationCts.Token);
            _logger.LogInformation("Tier migration loop started.");
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Beep streaming node is stopping.");
        await StopTierMigrationAsync().ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        await StopTierMigrationAsync().ConfigureAwait(false);
        await _node.DisposeAsync();
    }

    private async Task StopTierMigrationAsync()
    {
        if (_tierMigrationTask is null)
            return;

        try
        {
            _tierMigrationCts?.Cancel();
            await _tierMigrationTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected on host shutdown.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Tier migration loop stopped with an error.");
        }
        finally
        {
            _tierMigrationCts?.Dispose();
            _tierMigrationCts = null;
            _tierMigrationTask = null;
        }
    }
}
