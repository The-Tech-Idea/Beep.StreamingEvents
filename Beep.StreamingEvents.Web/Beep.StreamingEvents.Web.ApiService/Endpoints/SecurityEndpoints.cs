using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class SecurityEndpoints
{
    public static IEndpointRouteBuilder MapSecurityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Security).WithTags("Security");

        // Auth config
        group.MapGet("/auth-config", async (IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.GetAuthConfigAsync(ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.Ok(r.Value) : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("GetAuthConfig").WithSummary("Get current authentication configuration");

        group.MapPut("/auth-config", async (AuthConfigDto dto, IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.UpdateAuthConfigAsync(dto, ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.NoContent() : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("UpdateAuthConfig").WithSummary("Update authentication configuration");

        group.MapPost("/auth/test", async (IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.TestAuthConnectionAsync(ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.Ok(new { connected = true }) : Results.Ok(new { connected = false, error = r.ErrorMessage });
        }).WithName("TestAuthConnection").WithSummary("Test the configured auth provider connection");

        // Users & Roles
        group.MapGet("/users", async (IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.GetUsersAsync(ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.Ok(r.Value) : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("GetUsers").WithSummary("List user/principal role assignments");

        group.MapPost("/users", async (UserAssignmentModel model, IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.AssignUserRoleAsync(model, ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.NoContent() : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("AssignUserRole").WithSummary("Assign or update roles for a principal");

        group.MapDelete("/users/{principalId}", async (string principalId, IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.RevokeUserAccessAsync(principalId, ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.NoContent() : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("RevokeUserAccess").WithSummary("Revoke all access for a principal");

        // API Keys
        group.MapGet("/api-keys", async (IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.GetApiKeysAsync(ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.Ok(r.Value) : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("GetApiKeys").WithSummary("List API keys (plain key never returned)");

        group.MapPost("/api-keys", async (GenerateApiKeyModel model, IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.GenerateApiKeyAsync(model, ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.Ok(r.Value) : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("GenerateApiKey").WithSummary("Generate a new API key (returned once only)");

        group.MapDelete("/api-keys/{id}", async (string id, IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.RevokeApiKeyAsync(id, ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.NoContent() : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("RevokeApiKey").WithSummary("Revoke an API key immediately");

        // Audit log
        group.MapGet("/audit", async (
            IStreamingAdminService svc,
            string? principal, string? action, string? resource, string? result,
            DateTimeOffset? from, DateTimeOffset? to,
            int page = 1, int pageSize = 50,
            CancellationToken ct = default) =>
        {
            var filter = new AuditLogFilter
            {
                Principal = principal,
                Action    = action,
                Resource  = resource,
                Result    = result,
                From      = from,
                To        = to,
            };
            var r = await svc.GetAuditLogsAsync(filter, page, pageSize, ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.Ok(r.Value) : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("GetAuditLogs").WithSummary("Query the audit log (paginated, filterable)");

        group.MapGet("/audit/count", async (
            IStreamingAdminService svc,
            string? principal, string? action, string? resource, string? result,
            DateTimeOffset? from, DateTimeOffset? to,
            CancellationToken ct) =>
        {
            var filter = new AuditLogFilter
            {
                Principal = principal,
                Action = action,
                Resource = resource,
                Result = result,
                From = from,
                To = to,
            };
            var r = await svc.GetAuditLogTotalCountAsync(filter, ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.Ok(r.Value) : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("GetAuditLogCount").WithSummary("Total count of audit log entries");

        return app;
    }
}
