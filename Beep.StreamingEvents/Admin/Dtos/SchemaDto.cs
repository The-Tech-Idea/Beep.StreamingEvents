using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record SchemaDto
{
    public string          SchemaId      { get; init; } = string.Empty;
    public string          Subject       { get; init; } = string.Empty;
    public int             Version       { get; init; }
    public string          Format        { get; init; } = string.Empty;
    public string          Content       { get; init; } = string.Empty;
    public string          Compatibility { get; init; } = string.Empty;
    public DateTimeOffset? RegisteredAt  { get; init; }
}
