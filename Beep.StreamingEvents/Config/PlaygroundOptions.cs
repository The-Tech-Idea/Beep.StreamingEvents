using System;

namespace TheTechIdea.Beep.StreamandEvents.Config;

/// <summary>
/// Options for configuring a <see cref="PlaygroundMode"/> session.
/// </summary>
public sealed class PlaygroundOptions
{
    public string   InstanceId          { get; set; }
    public string[] DemoTopics          { get; set; }
    public bool     SeedSampleData      { get; set; } = true;
    public int      SampleMessageCount  { get; set; } = 10;
    public TimeSpan? AutoShutdownAfter  { get; set; }
}
