using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record SchemaValidationResultDto
{
    public bool                  IsValid { get; init; }
    public IReadOnlyList<string> Errors  { get; init; } = [];
}
