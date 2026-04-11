using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record LineageNodeDto
{
    public string                              Id       { get; init; } = string.Empty;
    public string                              Name     { get; init; } = string.Empty;
    public string                              Kind     { get; init; } = string.Empty;
    public IReadOnlyDictionary<string, string> Metadata { get; init; } = new Dictionary<string, string>();
}
