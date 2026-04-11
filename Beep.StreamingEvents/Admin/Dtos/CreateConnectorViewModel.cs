using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record CreateConnectorViewModel
{
    public string                     ConnectorName  { get; set; } = string.Empty;
    public string                     ConnectorClass { get; set; } = string.Empty;
    public string                     Topic          { get; set; } = string.Empty;
    public int                        TasksMax       { get; set; } = 1;
    public Dictionary<string, string> Properties     { get; set; } = new();
}
