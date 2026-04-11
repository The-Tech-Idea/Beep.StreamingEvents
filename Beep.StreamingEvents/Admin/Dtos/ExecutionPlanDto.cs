using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class ExecutionPlanDto
{
    public List<PlanStepDto> Steps { get; set; } = new();
}
