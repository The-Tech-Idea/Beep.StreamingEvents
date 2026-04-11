using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ConfigValidationResultDto
{
    public bool                               IsValid     { get; init; }
    public IReadOnlyList<ConfigDiagnosticDto> Diagnostics { get; init; } = [];
}
