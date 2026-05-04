using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ConsumerGroupStateTransitionDto
{
    public string         State       { get; init; } = string.Empty;
    public DateTimeOffset ObservedAt  { get; init; }
    public int            MemberCount { get; init; }
    public long           TotalLag    { get; init; }
}