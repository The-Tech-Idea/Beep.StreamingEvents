namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record SchemaRegisterViewModel
{
    public string Subject          { get; set; } = string.Empty;
    public string SchemaDefinition { get; set; } = string.Empty;
    public string Format           { get; set; } = "JSON";
    public string Compatibility    { get; set; } = "BACKWARD";
}
