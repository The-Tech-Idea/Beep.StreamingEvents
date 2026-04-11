using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record FunctionDetailDto
{
    public string   Name              { get; init; } = string.Empty;
    public string   Type              { get; init; } = string.Empty;
    public string   Status            { get; init; } = string.Empty;
    public string   InputTopic        { get; init; } = string.Empty;
    public string   OutputTopic       { get; init; } = string.Empty;
    public string?  DeadLetterTopic   { get; init; }
    public int      Parallelism       { get; init; }
    public string?  ClassName         { get; init; }
    public string?  Expression        { get; init; }
    public long     MessagesProcessed { get; init; }
    public long     ErrorCount        { get; init; }
    public string?  LastError         { get; init; }
    public DateTime DeployedAt        { get; init; }
    public IReadOnlyDictionary<string, string> Properties { get; init; } = new Dictionary<string, string>();
}
