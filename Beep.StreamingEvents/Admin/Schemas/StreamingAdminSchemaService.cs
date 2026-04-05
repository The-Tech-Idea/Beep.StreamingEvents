using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Schemas;

public sealed class StreamingAdminSchemaService : IStreamingAdminSchemaService
{
    private readonly ISchemaRegistry _schemaRegistry;
    private readonly ISchemaSubjectCatalog _schemaSubjectCatalog;
    private readonly ILogger<StreamingAdminService> _logger;

    public StreamingAdminSchemaService(
        ISchemaRegistry schemaRegistry,
        ISchemaSubjectCatalog schemaSubjectCatalog,
        ILogger<StreamingAdminService> logger)
    {
        ArgumentNullException.ThrowIfNull(schemaRegistry);
        ArgumentNullException.ThrowIfNull(schemaSubjectCatalog);
        ArgumentNullException.ThrowIfNull(logger);

        _schemaRegistry = schemaRegistry;
        _schemaSubjectCatalog = schemaSubjectCatalog;
        _logger = logger;
    }

    public async Task<OperationResult<PagedResult<SchemaDto>>> GetSchemasAsync(
        PaginationRequest pagination,
        CancellationToken ct = default)
    {
        try
        {
            var subjects = _schemaSubjectCatalog.ListSubjects();
            var dtos = new List<SchemaDto>();

            foreach (var subject in subjects)
            {
                var entry = await _schemaRegistry
                    .GetLatestSchemaAsync(subject, ct)
                    .ConfigureAwait(false);

                if (entry is not null)
                    dtos.Add(MapSchema(entry));
            }

            var paged = dtos.Skip(pagination.Skip).Take(pagination.PageSize).ToList();
            return OperationResult<PagedResult<SchemaDto>>.Ok(
                PagedResult<SchemaDto>.From(paged, dtos.Count, pagination.Page, pagination.PageSize));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list schemas");
            return OperationResult<PagedResult<SchemaDto>>.Fail(
                $"Failed to retrieve schemas: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<SchemaDto>> GetSchemaDetailAsync(
        string subject,
        CancellationToken ct = default)
    {
        try
        {
            var entry = await _schemaRegistry
                .GetLatestSchemaAsync(subject, ct)
                .ConfigureAwait(false);

            if (entry is null)
                return OperationResult<SchemaDto>.NotFound($"No schema found for subject '{subject}'");

            return OperationResult<SchemaDto>.Ok(MapSchema(entry));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get schema detail for {Subject}", subject);
            return OperationResult<SchemaDto>.Fail(
                $"Failed to retrieve schema: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<SchemaDto>> RegisterSchemaAsync(
        SchemaRegisterViewModel vm,
        CancellationToken ct = default)
    {
        try
        {
            var format = Enum.TryParse<StreamSchemaFormat>(vm.Format, ignoreCase: true, out var parsedFormat)
                ? parsedFormat
                : StreamSchemaFormat.Json;

            var entry = await _schemaRegistry
                .RegisterSchemaAsync(vm.Subject, vm.SchemaDefinition, format, ct)
                .ConfigureAwait(false);

            _schemaSubjectCatalog.Track(vm.Subject, format);

            return OperationResult<SchemaDto>.Ok(MapSchema(entry));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to register schema for {Subject}", vm.Subject);
            return OperationResult<SchemaDto>.Fail(
                $"Failed to register schema: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> DeleteSchemaAsync(
        string subject,
        CancellationToken ct = default)
    {
        try
        {
            var versions = await _schemaRegistry
                .ListVersionsAsync(subject, ct)
                .ConfigureAwait(false);

            foreach (var version in versions)
                await _schemaRegistry.DeleteSchemaAsync(subject, version, ct).ConfigureAwait(false);

            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete schema for {Subject}", subject);
            return OperationResult<bool>.Fail(
                $"Failed to delete schema: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<SchemaValidationResultDto>> ValidateSchemaAsync(
        SchemaRegisterViewModel vm,
        CancellationToken ct = default)
    {
        try
        {
            var result = await _schemaRegistry
                .CheckCompatibilityAsync(
                    vm.Subject,
                    vm.SchemaDefinition,
                    SchemaRegistryCompatibilityMode.Backward,
                    ct)
                .ConfigureAwait(false);

            return OperationResult<SchemaValidationResultDto>.Ok(new SchemaValidationResultDto
            {
                IsValid = result.IsCompatible,
                Errors = result.Violations?.ToList() ?? [],
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to validate schema for {Subject}", vm.Subject);
            return OperationResult<SchemaValidationResultDto>.Fail(
                $"Failed to validate schema: {ex.Message}", 500);
        }
    }

    private static SchemaDto MapSchema(SchemaEntry entry) => new()
    {
        Subject = entry.Subject,
        Version = entry.Version,
        Format = entry.Format.ToString(),
        Content = entry.SchemaDefinition,
        Compatibility = "Backward",
    };
}