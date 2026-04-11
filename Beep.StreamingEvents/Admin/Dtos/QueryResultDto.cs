using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class QueryResultDto
{
    public List<string>                      ColumnNames  { get; set; } = new();
    public List<Dictionary<string, object?>> Rows         { get; set; } = new();
    public string                            Mode         { get; set; } = "pull";
    public long                              ElapsedMs    { get; set; }
    public string?                           ErrorMessage { get; set; }
    public bool                              IsSuccess    => ErrorMessage is null;
}
