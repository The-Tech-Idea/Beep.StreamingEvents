using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ProduceMessageViewModel
{
    public string                     Topic       { get; set; } = string.Empty;
    public int?                       PartitionId { get; set; }
    public string?                    Key         { get; set; }
    public string                     Value       { get; set; } = string.Empty;
    public string                     ValueEncoding { get; set; } = "utf8";
    public Dictionary<string, string> Headers     { get; set; } = [];
}
