namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed class PlanStepDto
{
    public int    Step        { get; set; }
    public string Operation   { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public double EstCost     { get; set; }
}
