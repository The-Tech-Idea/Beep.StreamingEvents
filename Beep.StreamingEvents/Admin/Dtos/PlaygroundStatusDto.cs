using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record PlaygroundStatusDto
{
    public bool                  IsRunning  { get; init; }
    public string                InstanceId { get; init; } = string.Empty;
    public IReadOnlyList<string> DemoTopics { get; init; } = [];
}
