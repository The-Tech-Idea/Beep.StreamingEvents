namespace TheTechIdea.Beep.StreamandEvents.Config;

/// <summary>A topic to create as part of the bootstrap configuration.</summary>
public sealed class TopicDefinition
{
    public string TopicName      { get; set; } = "";
    public int    Partitions     { get; set; } = 1;
    public string RetentionDays  { get; set; } = "7";   // stored as free-form for display; NodeConfigWriter converts

    public override string ToString() => $"{TopicName} ({Partitions}p, {RetentionDays}d)";
}
