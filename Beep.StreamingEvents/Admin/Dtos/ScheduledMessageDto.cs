using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class ScheduledMessageDto
{
    public string         ScheduleId   { get; set; }
    public string         Topic        { get; set; }
    public string         EventId      { get; set; }
    public DateTimeOffset DeliverAt    { get; set; }
    public DateTimeOffset CreatedAt    { get; set; }
    public string         Status       { get; set; }
    public string         PartitionKey { get; set; }
}
