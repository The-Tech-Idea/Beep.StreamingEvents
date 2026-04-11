using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record SagaInstanceDto
{
    public string                     SagaId        { get; init; } = string.Empty;
    public string                     SagaType      { get; init; } = string.Empty;
    public string                     Status        { get; init; } = string.Empty;
    public DateTimeOffset             StartedAt     { get; init; }
    public DateTimeOffset?            CompletedAt   { get; init; }
    public string?                    FailureReason { get; init; }
    public string?                    CurrentStep   { get; init; }
    public IReadOnlyList<SagaStepDto> Steps         { get; init; } = [];
}
