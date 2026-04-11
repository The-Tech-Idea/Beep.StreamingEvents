namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class SetTenantQuotaViewModel
{
    public string TenantId              { get; set; }
    public int?   MaxTopics             { get; set; }
    public int?   MaxPartitionsPerTopic { get; set; }
    public long?  MaxStorageBytes       { get; set; }
    public int?   MaxMessagesPerSecond  { get; set; }
    public int?   MaxConsumerGroups     { get; set; }
    public string Enforcement           { get; set; } = "Hard";
}
