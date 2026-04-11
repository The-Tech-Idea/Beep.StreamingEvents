namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record PlaygroundStartViewModel
{
    public string[] DemoTopics         { get; set; }
    public bool     SeedSampleData     { get; set; } = true;
    public int      SampleMessageCount { get; set; } = 10;
    public int?     AutoShutdownSeconds { get; set; }
}
