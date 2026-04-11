namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Categorises why an operator action failed.</summary>
public enum OperatorErrorCategory
{
    None,
    Validation,
    Conflict,
    NotFound,
    Unsupported,
    Cancelled,
    Unexpected,
}
