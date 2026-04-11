namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class KvEntryDto
{
    public string  Bucket   { get; set; } = "";
    public string  Key      { get; set; } = "";
    public string? Value    { get; set; }
    public long    Revision { get; set; }
}
