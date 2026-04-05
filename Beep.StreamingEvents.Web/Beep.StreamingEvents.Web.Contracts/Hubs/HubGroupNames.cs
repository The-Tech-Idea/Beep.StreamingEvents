namespace Beep.StreamingEvents.Web.Contracts.Hubs;

/// <summary>Constant group name strings used by the streaming SignalR hub.</summary>
public static class HubGroupNames
{
    public const string Metrics      = "metrics";
    public const string NodeStatus   = "node-status";
    public const string DlqAlerts    = "dlq-alerts";
    public const string SchemaAlerts = "schema-alerts";

    /// <summary>Returns the event-tail group name for a specific topic/partition.</summary>
    public static string EventTail(string topic, int partition) => $"tail:{topic}:{partition}";

    /// <summary>Returns the migration progress group name for a specific migration run.</summary>
    public static string Migration(string migrationId) => $"migration:{migrationId}";
}
