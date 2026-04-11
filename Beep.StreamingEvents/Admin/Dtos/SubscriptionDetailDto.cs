using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record SubscriptionDetailDto
{
    public string                             Topic             { get; init; } = string.Empty;
    public string                             SubscriptionName  { get; init; } = string.Empty;
    public string                             Type              { get; init; } = string.Empty;
    public int                                ConsumerCount     { get; init; }
    public string                             State             { get; init; } = string.Empty;
    public string?                            ActiveConsumer    { get; init; }
    public IReadOnlyList<string>              Standbys          { get; init; } = [];
    public IReadOnlyDictionary<string, int>?  BucketAssignments { get; init; }
    public DateTime?                          CreatedAt         { get; init; }
}
