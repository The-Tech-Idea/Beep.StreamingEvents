using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class SchemaEndpoints
{
    public static IEndpointRouteBuilder MapSchemaEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Schemas).WithTags("Schemas");

        group.MapGet("", async (
            IStreamingAdminService service,
            int page = 1, int pageSize = 25,
            CancellationToken ct = default) =>
        {
            var result = await service.GetSchemasAsync(new PaginationRequest { Page = page, PageSize = pageSize }, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetSchemas")
        .WithSummary("List registered schemas");

        group.MapGet("/{subject}", async (
            string subject, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetSchemaDetailAsync(subject, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetSchemaDetail")
        .WithSummary("Get latest schema for a subject");

        group.MapGet("/{subject}/{version:int}", async (
            string subject,
            int version,
            ISchemaRegistry registry,
            ISchemaSubjectCatalog subjectCatalog,
            CancellationToken ct) =>
        {
            try
            {
                var entry = await registry.GetSchemaByVersionAsync(subject, version, ct).ConfigureAwait(false);
                return entry is null
                    ? Results.NotFound()
                    : Results.Ok(MapSchema(entry, subjectCatalog.GetMode(subject)));
            }
            catch (Exception ex)
            {
                return Results.Problem($"Failed to retrieve schema: {ex.Message}", statusCode: 500);
            }
        })
        .WithName("GetSchemaDetailByVersion")
        .WithSummary("Get a specific schema version for a subject");

        group.MapPost("", async (
            SchemaRegisterViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.RegisterSchemaAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"{ApiRouteConstants.Schemas}/{vm.Subject}", result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("RegisterSchema")
        .WithSummary("Register a new schema");

        group.MapDelete("/{subject}", async (
            string subject, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteSchemaAsync(subject, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.NoContent() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeleteSchema")
        .WithSummary("Delete a schema subject");

        group.MapDelete("/{subject}/{version:int}", async (
            string subject,
            int version,
            ISchemaRegistry registry,
            CancellationToken ct) =>
        {
            try
            {
                await registry.DeleteSchemaAsync(subject, version, ct).ConfigureAwait(false);
                return Results.NoContent();
            }
            catch (Exception ex)
            {
                return Results.Problem($"Failed to delete schema: {ex.Message}", statusCode: 500);
            }
        })
        .WithName("DeleteSchemaVersion")
        .WithSummary("Delete a specific schema version");

        group.MapPost("/validate", async (
            SchemaRegisterViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ValidateSchemaAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ValidateSchema")
        .WithSummary("Check schema compatibility");

        return app;
    }

    private static SchemaDto MapSchema(
        SchemaEntry entry,
        SchemaRegistryCompatibilityMode compatibilityMode) =>
        new()
        {
            SchemaId = entry.SchemaId.ToString(),
            Subject = entry.Subject,
            Version = entry.Version,
            Format = entry.Format.ToString(),
            Content = entry.SchemaDefinition,
            Compatibility = compatibilityMode.ToString(),
            RegisteredAt = entry.RegisteredAt,
        };
}
