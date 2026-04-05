namespace Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

/// <summary>Real-time node status push payload.</summary>
public sealed record NodeStatusViewModel
{
    public required string NodeId       { get; init; }
    public required string Role         { get; init; } // ControllerBroker | Broker | Observer
    public required bool   IsHealthy    { get; init; }
    public required int    PartitionCount { get; init; }
    public          DateTimeOffset At   { get; init; } = DateTimeOffset.UtcNow;
}
