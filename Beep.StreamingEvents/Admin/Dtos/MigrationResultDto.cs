using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record MigrationResultDto
{
    public bool                            Success             { get; init; }
    public int                             StepsCompleted      { get; init; }
    public int                             StepsFailed         { get; init; }
    public int                             StepsSkipped        { get; init; }
    public long                            MessagesTransferred { get; init; }
    public double                          ElapsedMs           { get; init; }
    public IReadOnlyList<MigrationStepDto> Steps               { get; init; } = [];
}
