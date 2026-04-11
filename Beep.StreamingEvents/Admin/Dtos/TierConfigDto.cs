namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record TierConfigDto
{
    public string  Level                { get; init; } = string.Empty;
    public long    AgeThresholdMs       { get; init; }
    public string  ProviderName         { get; init; } = string.Empty;
    public string? BucketName           { get; init; }
    public bool    CompressOnMigrate    { get; init; } = true;
    public string  CompressionAlgorithm { get; init; } = "gzip";
}
