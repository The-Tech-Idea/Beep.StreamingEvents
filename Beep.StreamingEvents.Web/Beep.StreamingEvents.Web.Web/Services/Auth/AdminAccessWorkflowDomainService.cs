using Beep.StreamingEvents.Web.Web.Services.UX;

namespace Beep.StreamingEvents.Web.Web.Services.Auth;

public interface IAdminAccessWorkflowDomainService
{
    string GetHomeRoute(UIMode mode);
    string GetInvalidCredentialsMessage();
}

public sealed class AdminAccessWorkflowDomainService : IAdminAccessWorkflowDomainService
{
    public string GetHomeRoute(UIMode mode)
        => UIModeRoutePolicy.GetHomeRoute(mode);

    public string GetInvalidCredentialsMessage()
        => "Invalid email or password.";
}