using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Hubs;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using Microsoft.AspNetCore.SignalR;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Web.ApiService.Hubs.Broadcasters;

/// <summary>
/// Monitors DLQ depths and pushes <see cref="DlqAlertViewModel"/> to the
/// <c>dlq-alerts</c> group when thresholds are exceeded.
/// </summary>
public sealed class DlqAlertBroadcaster : BackgroundService
{
    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(15);
    private const long DlqAlertThreshold = 10;

    private readonly IHubContext<StreamingHub, IStreamingHubClient> _hub;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly EventStreamingCoordinator _coordinator;
    private readonly ILogger<DlqAlertBroadcaster> _logger;

    public DlqAlertBroadcaster(
        IHubContext<StreamingHub, IStreamingHubClient> hub,
        IServiceScopeFactory scopeFactory,
        EventStreamingCoordinator coordinator,
        ILogger<DlqAlertBroadcaster> logger)
    {
        _hub = hub;
        _scopeFactory = scopeFactory;
        _coordinator = coordinator;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("DlqAlertBroadcaster started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            var scope = _scopeFactory.CreateAsyncScope();
            try
            {
                await Task.Delay(_interval, stoppingToken).ConfigureAwait(false);

                var adminService = scope.ServiceProvider.GetRequiredService<IStreamingAdminService>();

                var dlqTopics = _coordinator.AllTopics
                    .Select(t => t.ResolvedTopicName)
                    .Where(n => n.Contains("dlq", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (dlqTopics.Count == 0)
                {
                    // Check for standard DLQ naming convention: topic.dlq
                    var allTopics = _coordinator.AllTopics.Select(t => t.ResolvedTopicName).ToList();
                    dlqTopics = allTopics
                        .Select(t => $"{t}.dlq")
                        .Where(dlqName => allTopics.Contains(dlqName, StringComparer.Ordinal))
                        .ToList();
                }

                foreach (var dlqTopic in dlqTopics)
                {
                    var result = await adminService.GetDlqEntriesAsync(
                        dlqTopic,
                        new PaginationRequest { Page = 1, PageSize = 1 },
                        stoppingToken).ConfigureAwait(false);

                    if (!result.IsSuccess || result.Value is null)
                        continue;

                    var depth = result.Value.TotalCount;
                    var exceeded = depth >= DlqAlertThreshold;

                    if (!exceeded)
                        continue;

                    var originalTopic = dlqTopic.EndsWith(".dlq", StringComparison.OrdinalIgnoreCase)
                        ? dlqTopic[..^4]
                        : dlqTopic;

                    var alert = new DlqAlertViewModel
                    {
                        Topic = originalTopic,
                        DlqDepth = depth,
                        ThresholdExceeded = true,
                        Timestamp = DateTimeOffset.UtcNow,
                    };

                    await _hub.Clients
                        .Group(HubGroupNames.DlqAlerts)
                        .DlqAlertFiredAsync(alert, stoppingToken)
                        .ConfigureAwait(false);

                    _logger.LogWarning("DLQ alert: {DlqTopic} depth={Depth} exceeds threshold={Threshold}",
                        dlqTopic, depth, DlqAlertThreshold);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error broadcasting DLQ alerts.");
            }
            finally
            {
                await scope.DisposeAsync().ConfigureAwait(false);
            }
        }

        _logger.LogInformation("DlqAlertBroadcaster stopped.");
    }
}
