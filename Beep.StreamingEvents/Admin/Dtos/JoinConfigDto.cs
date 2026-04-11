namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record JoinConfigDto
{
    public string  RightTopic         { get; set; } = string.Empty;
    public string  Type               { get; set; } = "Inner";
    public string  Window             { get; set; } = "00:05:00";
    public string? LeftKeyExpression  { get; set; }
    public string? RightKeyExpression { get; set; }
}
