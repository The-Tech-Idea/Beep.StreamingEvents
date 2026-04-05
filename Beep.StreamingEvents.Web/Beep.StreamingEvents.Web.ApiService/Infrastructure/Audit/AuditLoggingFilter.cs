using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.ApiService.Infrastructure.Audit;

/// <summary>
/// Minimal API endpoint filter that appends an audit entry for every
/// write (non-GET) request that passes through a tagged endpoint.
/// </summary>
public sealed class AuditLoggingFilter(TheTechIdea.Beep.StreamandEvents.Admin.Security.IAuditLogStore store) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var result = await next(ctx);

        // Only log non-GET operations
        if (!string.Equals(ctx.HttpContext.Request.Method, "GET", StringComparison.OrdinalIgnoreCase))
        {
            var entry = new AuditLogEntryDto
            {
                EntryId   = Guid.NewGuid().ToString(),
                Timestamp = DateTimeOffset.UtcNow,
                Principal = ctx.HttpContext.User.Identity?.Name ?? "anonymous",
                Action    = ctx.HttpContext.GetEndpoint()?.DisplayName ?? ctx.HttpContext.Request.Path,
                Resource  = ctx.HttpContext.Request.RouteValues
                               .TryGetValue("id", out var id) ? id?.ToString() ?? string.Empty : string.Empty,
                Tenant    = ctx.HttpContext.User.FindFirst("tenant")?.Value ?? string.Empty,
                IpAddress = ctx.HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                Result    = ctx.HttpContext.Response.StatusCode < 400 ? "Ok"
                          : ctx.HttpContext.Response.StatusCode == 403 ? "Denied"
                          : "Error",
            };

            await store.AppendAsync(entry, ctx.HttpContext.RequestAborted);
        }

        return result;
    }
}
