namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class KvBucketSummaryDto
{
    public string BucketName     { get; set; }
    public long   KeyCount       { get; set; }
    public long   TotalRevisions { get; set; }
    public long   SizeBytes      { get; set; }
}
