using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ConsumerMemberDto
{
    public string                MemberId       { get; init; } = string.Empty;
    public string                ClientId       { get; init; } = string.Empty;
    public string                Host           { get; init; } = string.Empty;
    public IReadOnlyList<string> AssignedTopics { get; init; } = [];
}
