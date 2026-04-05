using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    public Task<OperationResult<IReadOnlyList<AdminCapabilityDto>>> GetCapabilitiesAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<AdminCapabilityDto>>("/api/v1/observability/capabilities", ct);
}