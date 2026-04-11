using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record DeployFunctionViewModel
{
    public string                     Name                { get; set; } = string.Empty;
    public string                     InputTopic          { get; set; } = string.Empty;
    public string                     OutputTopic         { get; set; } = string.Empty;
    public string?                    DeadLetterTopic     { get; set; }
    public string                     Type                { get; set; } = "Filter";
    public int                        Parallelism         { get; set; } = 1;
    public string?                    ClassName           { get; set; }
    public string?                    Expression          { get; set; }
    public string?                    KeyExpression       { get; set; }
    public string?                    AggregateExpression { get; set; }
    public WindowConfigDto?           Window              { get; set; }
    public JoinConfigDto?             Join                { get; set; }
    public int                        MaxRetries          { get; set; } = 3;
    public Dictionary<string, string> Properties          { get; set; } = new();
}
