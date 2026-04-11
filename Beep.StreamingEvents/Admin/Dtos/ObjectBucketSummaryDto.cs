namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class ObjectBucketSummaryDto
{
    public string BucketName     { get; set; }
    public long   ObjectCount    { get; set; }
    public long   TotalSizeBytes { get; set; }
}
