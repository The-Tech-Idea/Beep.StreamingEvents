namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class ObjectBucketDetailDto
{
    public string BucketName             { get; set; }
    public int    DefaultChunkSizeBytes  { get; set; }
    public long?  MaxObjectSizeBytes     { get; set; }
    public long   ObjectCount            { get; set; }
    public long   TotalSizeBytes         { get; set; }
}
