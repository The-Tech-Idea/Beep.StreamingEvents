using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ConsumerGroupDetailDto
{
    public string                             GroupId       { get; init; } = string.Empty;
    public string                             State         { get; init; } = string.Empty;
    public int                                MemberCount   { get; init; }
    public long                               TotalLag      { get; init; }
    public IReadOnlyList<string>              Topics        { get; init; } = [];
    public IReadOnlyList<ConsumerMemberDto>   Members       { get; init; } = [];
    public IReadOnlyList<PartitionLagDto>     PartitionLags { get; init; } = [];
    public IReadOnlyList<ConsumerGroupStateTransitionDto> StateHistory  { get; init; } = [];
}
