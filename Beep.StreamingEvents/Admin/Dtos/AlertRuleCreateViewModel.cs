namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record AlertRuleCreateViewModel
{
    public string Name      { get; set; } = string.Empty;
    public string Metric    { get; set; } = string.Empty;
    public string Operator  { get; set; } = "gt";
    public double Threshold { get; set; }
    public string Duration  { get; set; } = "PT5M";
    public string Severity  { get; set; } = "Warning";
}
