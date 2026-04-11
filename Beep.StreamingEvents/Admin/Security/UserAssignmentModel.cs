using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Security;

public sealed record UserAssignmentModel
{
    public string       PrincipalId { get; set; } = string.Empty;
    public string       Email       { get; set; } = string.Empty;
    public List<string> Roles       { get; set; } = [];
    public List<string> TenantScope { get; set; } = [];
}
