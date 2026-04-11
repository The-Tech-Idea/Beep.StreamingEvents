using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record FunctionSummaryDto
{
    public string   Name              { get; init; } = string.Empty;
    public string   Type              { get; init; } = string.Empty;
    public string   Status            { get; init; } = string.Empty;
    public string   InputTopic        { get; init; } = string.Empty;
    public string   OutputTopic       { get; init; } = string.Empty;
    public int      Parallelism       { get; init; }
    public long     MessagesProcessed { get; init; }
    public long     ErrorCount        { get; init; }
    public DateTime DeployedAt        { get; init; }
}
