namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record SetTieredStorageViewModel
{
    public bool           Enabled { get; set; }
    public TierConfigDto? Warm    { get; set; }
    public TierConfigDto? Cold    { get; set; }
    public TierConfigDto? Archive { get; set; }
}
