using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record MigrationPlanDto
{
    public string                          SourceBrokerType { get; init; } = string.Empty;
    public IReadOnlyList<MigrationStepDto> Steps            { get; init; } = [];
    public IReadOnlyList<string>           Warnings         { get; init; } = [];
}
