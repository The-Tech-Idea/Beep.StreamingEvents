using System.Collections.Concurrent;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Hubs;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using Microsoft.AspNetCore.SignalR;

namespace Beep.StreamingEvents.Web.ApiService.Hubs.Broadcasters;

/// <summary>
/// Periodically checks broker node health and pushes <see cref="NodeStatusViewModel"/>
/// changes to the <c>node-status</c> group. Only nodes whose status or role changed
/// since the last poll are broadcast to reduce chatter.
/// </summary>
public sealed class NodeStatusBroadcaster : BackgroundService
{
    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(10);

    private readonly IHubContext<StreamingHub, IStreamingHubClient> _hub;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<NodeStatusBroadcaster> _logger;
    private readonly ConcurrentDictionary<string, (string Role, string Status, int Partitions)> _previousState = new();

    public NodeStatusBroadcaster(
        IHubContext<StreamingHub, IStreamingHubClient> hub,
        IServiceScopeFactory scopeFactory,
        ILogger<NodeStatusBroadcaster> logger)
    {
        _hub = hub;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("NodeStatusBroadcaster started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            var scope = _scopeFactory.CreateAsyncScope();
            try
            {
                await Task.Delay(_interval, stoppingToken).ConfigureAwait(false);

                var adminService = scope.ServiceProvider.GetRequiredService<IStreamingAdminService>();

                var result = await adminService.GetNodesAsync(stoppingToken).ConfigureAwait(false);
                if (!result.IsSuccess || result.Value is null)
                {
                    _logger.LogWarning("Node status fetch failed: {Error}", result.ErrorMessage);
                    continue;
                }

                foreach (var node in result.Value)
                {
                    var current = (node.Role, node.Status, node.AssignedPartitionCount);
                    var changed = !_previousState.TryGetValue(node.NodeId, out var prev) || prev != current;

                    _previousState[node.NodeId] = current;

                    if (!changed) continue;

                    var vm = new NodeStatusViewModel
                    {
                        NodeId = node.NodeId,
                        Role = node.Role,
                        IsHealthy = string.Equals(node.Status, "Running", StringComparison.OrdinalIgnoreCase),
                        PartitionCount = node.AssignedPartitionCount,
                        At = DateTimeOffset.UtcNow,
                    };

                    await _hub.Clients
                        .Group(HubGroupNames.NodeStatus)
                        .NodeStatusChangedAsync(vm, stoppingToken)
                        .ConfigureAwait(false);
                }

                // Detect removed nodes.
                var currentIds = result.Value.Select(n => n.NodeId).ToHashSet(StringComparer.Ordinal);
                foreach (var removedId in _previousState.Keys.Except(currentIds))
                {
                    _previousState.TryRemove(removedId, out _);

                    var vm = new NodeStatusViewModel
                    {
                        NodeId = removedId,
                        Role = "Unknown",
                        IsHealthy = false,
                        PartitionCount = 0,
                        At = DateTimeOffset.UtcNow,
                    };

                    await _hub.Clients
                        .Group(HubGroupNames.NodeStatus)
                        .NodeStatusChangedAsync(vm, stoppingToken)
                        .ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error broadcasting node status.");
            }
            finally
            {
                await scope.DisposeAsync().ConfigureAwait(false);
            }
        }

        _logger.LogInformation("NodeStatusBroadcaster stopped.");
    }
}
