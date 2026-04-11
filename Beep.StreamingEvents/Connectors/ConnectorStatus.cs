namespace TheTechIdea.Beep.StreamandEvents.Connectors;

/// <summary>Lifecycle status of a connector instance.</summary>
public enum ConnectorStatus
{
    Unassigned = 0,
    Running    = 1,
    Paused     = 2,
    Failed     = 3,
    Stopped    = 4
}
