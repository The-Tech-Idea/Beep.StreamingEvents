namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ConfigValidationRequestDto
{
    public string ConfigJson { get; set; } = string.Empty;
}
