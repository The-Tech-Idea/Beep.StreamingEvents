using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.ApiService.Infrastructure.Audit;

/// <summary>
/// Minimal API endpoint filter that appends an audit entry for every
/// write (non-GET) request that passes through a tagged endpoint.
/// </summary>
public sealed class AuditLoggingFilter(TheTechIdea.Beep.StreamandEvents.Admin.Security.IAuditLogStore store) : IEndpointFilter
{
    private static readonly string[] PreferredResourceKeys =
    [
        "nodeId",
        "id",
        "topic",
        "topicName",
        "groupId",
        "subscriptionName",
        "tenantId",
        "clusterId",
        "connectorName",
        "functionName",
        "policyName",
        "bucketName",
        "keyId",
        "subject",
        "principalId",
        "consumerId",
        "ruleId",
        "sagaId"
    ];

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var result = await next(ctx).ConfigureAwait(false);

        // Only log non-GET operations
        if (!string.Equals(ctx.HttpContext.Request.Method, "GET", StringComparison.OrdinalIgnoreCase))
        {
            var request = ctx.HttpContext.Request;
            var entry = new AuditLogEntryDto
            {
                EntryId   = Guid.NewGuid().ToString(),
                Timestamp = DateTimeOffset.UtcNow,
                Principal = ctx.HttpContext.User.Identity?.Name ?? "anonymous",
                Action    = ctx.HttpContext.GetEndpoint()?.DisplayName ?? $"{request.Method} {request.Path}",
                Resource  = ResolveResource(request.RouteValues),
                Details   = BuildDetails(request),
                Tenant    = ctx.HttpContext.User.FindFirst("tenant")?.Value ?? string.Empty,
                IpAddress = ctx.HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                Result    = ctx.HttpContext.Response.StatusCode < 400 ? "Ok"
                          : ctx.HttpContext.Response.StatusCode == 403 ? "Denied"
                          : "Error",
            };

            await store.AppendAsync(entry, ctx.HttpContext.RequestAborted).ConfigureAwait(false);
        }

        return result;
    }

    private static string ResolveResource(RouteValueDictionary routeValues)
    {
        foreach (var key in PreferredResourceKeys)
        {
            if (routeValues.TryGetValue(key, out var value) && value is not null)
                return value.ToString() ?? string.Empty;
        }

        foreach (var pair in routeValues)
        {
            if (pair.Value is not null)
                return pair.Value.ToString() ?? string.Empty;
        }

        return string.Empty;
    }

    private static string? BuildDetails(HttpRequest request)
    {
        var routePairs = request.RouteValues
            .Where(pair => pair.Value is not null)
            .Select(pair => $"{pair.Key}={pair.Value}")
            .ToArray();

        var path = $"{request.Method} {request.Path}";
        return routePairs.Length == 0 ? path : $"{path} ({string.Join(", ", routePairs)})";
    }
}
