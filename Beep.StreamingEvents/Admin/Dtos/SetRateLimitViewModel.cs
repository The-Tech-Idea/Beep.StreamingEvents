namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class SetRateLimitViewModel
{
    public string ClientId             { get; set; }
    public string Topic                { get; set; } = "*";
    public int?   MaxMessagesPerSecond { get; set; }
    public long?  MaxBytesPerSecond    { get; set; }
    public double BurstMultiplier      { get; set; } = 1.5;
    public int    WindowSizeSeconds    { get; set; } = 1;
}
