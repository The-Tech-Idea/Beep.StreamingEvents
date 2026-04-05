using Beep.StreamingEvents.Web.ApiService.Hubs;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

internal static class SignalREndpoints
{
    internal static WebApplication MapSignalRHubs(this WebApplication app)
    {
        app.MapHub<StreamingHub>("/hubs/streaming");
        return app;
    }
}
