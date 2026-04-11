using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record LineageGraphDto
{
    public IReadOnlyList<LineageNodeDto> Nodes { get; init; } = [];
    public IReadOnlyList<LineageEdgeDto> Edges { get; init; } = [];
}
