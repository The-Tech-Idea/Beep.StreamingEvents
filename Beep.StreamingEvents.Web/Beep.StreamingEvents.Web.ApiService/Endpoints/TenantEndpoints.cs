using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class TenantEndpoints
{
    public static IEndpointRouteBuilder MapTenantEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Tenants).WithTags("Tenants");

        group.MapGet("/{tenantId}", async (
            string tenantId, IStreamingAdminService service, CancellationToken ct = default) =>
        {
            var result = await service.GetTenantDetailAsync(tenantId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetTenantDetail")
        .WithSummary("Get tenant details");

        group.MapGet("", async (
            IStreamingAdminService service,
            int page = 1, int pageSize = 25,
            CancellationToken ct = default) =>
        {
            var result = await service.GetTenantsAsync(new PaginationRequest { Page = page, PageSize = pageSize }, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetTenants")
        .WithSummary("List active tenants");

        group.MapPost("", async (
            TenantCreateViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.CreateTenantAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"{ApiRouteConstants.Tenants}/{vm.TenantId}", result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("CreateTenant")
        .WithSummary("Register a new tenant");

        group.MapPut("/{tenantId}", async (
            string tenantId, TenantCreateViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.UpdateTenantAsync(tenantId, vm, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("UpdateTenant")
        .WithSummary("Update tenant quota settings");

        group.MapDelete("/{tenantId}", async (
            string tenantId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteTenantAsync(tenantId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeleteTenant")
        .WithSummary("Delete a tenant");

        group.MapPatch("/{tenantId}/suspend", async (
            string tenantId, TenantSuspendRequest request, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.SuspendTenantAsync(tenantId, request.Reason ?? "Suspended from web admin", ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("SuspendTenant")
        .WithSummary("Suspend a tenant");

        group.MapPatch("/{tenantId}/activate", async (
            string tenantId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ActivateTenantAsync(tenantId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ActivateTenant")
        .WithSummary("Activate a suspended tenant");

        return app;
    }

    private sealed record TenantSuspendRequest(string? Reason);
}
