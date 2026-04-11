namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class CreateObjectBucketViewModel
{
    public string BucketName             { get; set; }
    public int    DefaultChunkSizeBytes  { get; set; } = 131072;
    public long?  MaxObjectSizeBytes     { get; set; }
}
