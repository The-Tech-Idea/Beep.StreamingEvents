using Beep.StreamingEvents.Web.Contracts.Hubs;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using TheTechIdea.Beep.StreamandEvents.Admin;
using Microsoft.AspNetCore.SignalR;

namespace Beep.StreamingEvents.Web.ApiService.Hubs.Broadcasters;

/// <summary>
/// Periodically pushes a <see cref="MetricsSnapshotViewModel"/> to all clients
/// subscribed to the <c>metrics</c> group.
/// </summary>
public sealed class MetricsBroadcaster : BackgroundService
{
    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(5);

    private readonly IHubContext<StreamingHub, IStreamingHubClient> _hub;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MetricsBroadcaster> _logger;

    public MetricsBroadcaster(
        IHubContext<StreamingHub, IStreamingHubClient> hub,
        IServiceScopeFactory scopeFactory,
        ILogger<MetricsBroadcaster> logger)
    {
        _hub = hub;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("MetricsBroadcaster started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            var scope = _scopeFactory.CreateAsyncScope();
            try
            {
                await Task.Delay(_interval, stoppingToken).ConfigureAwait(false);

                var adminService = scope.ServiceProvider.GetRequiredService<IStreamingAdminService>();

                var result = await adminService.GetCurrentMetricsAsync(stoppingToken).ConfigureAwait(false);
                if (!result.IsSuccess)
                {
                    _logger.LogWarning("Metrics fetch failed: {Error}", result.ErrorMessage);
                    continue;
                }

                var snapshot = new MetricsSnapshotViewModel
                {
                    Metrics = result.Value ?? [],
                    At = DateTimeOffset.UtcNow,
                };

                await _hub.Clients
                    .Group(HubGroupNames.Metrics)
                    .MetricsUpdatedAsync(snapshot, stoppingToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error broadcasting metrics snapshot.");
            }
            finally
            {
                await scope.DisposeAsync().ConfigureAwait(false);
            }
        }

        _logger.LogInformation("MetricsBroadcaster stopped.");
    }
}
