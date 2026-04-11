using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record SagaStepDto
{
    public string          StepName     { get; init; } = string.Empty;
    public string          Status       { get; init; } = string.Empty;
    public DateTimeOffset? StartedAt    { get; init; }
    public DateTimeOffset? CompletedAt  { get; init; }
    public string?         ErrorMessage { get; init; }
}
