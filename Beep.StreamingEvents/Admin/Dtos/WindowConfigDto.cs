namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record WindowConfigDto
{
    public string  Type        { get; set; } = "Tumbling";
    public string  Size        { get; set; } = "00:05:00";
    public string? Slide       { get; set; }
    public string? Gap         { get; set; }
    public string? GracePeriod { get; set; }
}
