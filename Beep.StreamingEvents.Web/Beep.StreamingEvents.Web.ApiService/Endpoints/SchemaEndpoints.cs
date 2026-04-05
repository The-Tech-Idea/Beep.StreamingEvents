using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class SchemaEndpoints
{
    public static IEndpointRouteBuilder MapSchemaEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Schemas).WithTags("Schemas").WithOpenApi();

        group.MapGet("/", async (
            IStreamingAdminService service,
            int page = 1, int pageSize = 25,
            CancellationToken ct = default) =>
        {
            var result = await service.GetSchemasAsync(new PaginationRequest { Page = page, PageSize = pageSize }, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetSchemas")
        .WithSummary("List registered schemas");

        group.MapGet("/{subject}", async (
            string subject, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetSchemaDetailAsync(subject, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetSchemaDetail")
        .WithSummary("Get latest schema for a subject");

        group.MapPost("/", async (
            SchemaRegisterViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.RegisterSchemaAsync(vm, ct);
            return result.IsSuccess
                ? Results.Created($"{ApiRouteConstants.Schemas}/{vm.Subject}", result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("RegisterSchema")
        .WithSummary("Register a new schema");

        group.MapDelete("/{subject}", async (
            string subject, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteSchemaAsync(subject, ct);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeleteSchema")
        .WithSummary("Delete a schema subject");

        group.MapPost("/validate", async (
            SchemaRegisterViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ValidateSchemaAsync(vm, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ValidateSchema")
        .WithSummary("Check schema compatibility");

        return app;
    }
}
