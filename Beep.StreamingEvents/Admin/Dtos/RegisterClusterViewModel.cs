namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record RegisterClusterViewModel
{
    public string ClusterId { get; set; } = string.Empty;
    public string Endpoint  { get; set; } = string.Empty;
    public string Region    { get; set; } = string.Empty;
    public string Role      { get; set; } = "Primary";
    public string AuthToken { get; set; } = string.Empty;
}
