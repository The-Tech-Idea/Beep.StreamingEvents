using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace Beep.StreamingEvents.Web.ApiService.Services;

/// <summary>
/// Seeds one schema and one DLQ entry into the in-memory admin services so
/// the beginner schema and reliability screens have stable development data.
/// </summary>
public sealed class DevelopmentVisualSeedService : IHostedService
{
    private const string DefaultDlqTopic = "__dlq";
    private const string SeedSubject = "orders.visual-check";
    private const string SeedEventId = "seed-dlq-visual-check-1";

    private const string SeedSchema = """
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "title": "Orders Visual Check",
  "type": "object",
  "required": ["orderId", "status", "total"],
  "properties": {
    "orderId": { "type": "string" },
    "status": { "type": "string" },
    "total": { "type": "number" }
  }
}
""";

    private const string SeedPayload = """
{
  "orderId": "ORD-VISUAL-001",
  "status": "FailedValidation",
  "total": 149.95
}
""";

    private readonly ISchemaRegistry _schemaRegistry;
    private readonly ISchemaSubjectCatalog _subjectCatalog;
    private readonly IDlqReprocessor _dlqReprocessor;
    private readonly ILogger<DevelopmentVisualSeedService> _logger;

    public DevelopmentVisualSeedService(
        ISchemaRegistry schemaRegistry,
        ISchemaSubjectCatalog subjectCatalog,
        IDlqReprocessor dlqReprocessor,
        ILogger<DevelopmentVisualSeedService> logger)
    {
        _schemaRegistry = schemaRegistry;
        _subjectCatalog = subjectCatalog;
        _dlqReprocessor = dlqReprocessor;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await SeedSchemaAsync(cancellationToken).ConfigureAwait(false);
        await SeedDlqAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task SeedSchemaAsync(CancellationToken cancellationToken)
    {
        var existing = await _schemaRegistry.GetLatestSchemaAsync(SeedSubject, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return;

        await _schemaRegistry
            .RegisterSchemaAsync(SeedSubject, SeedSchema, StreamSchemaFormat.Json, cancellationToken)
            .ConfigureAwait(false);

        _subjectCatalog.Track(SeedSubject, StreamSchemaFormat.Json);
        _logger.LogInformation("Seeded development schema {Subject}", SeedSubject);
    }

    private async Task SeedDlqAsync(CancellationToken cancellationToken)
    {
        if (_dlqReprocessor is not InMemoryDlqReprocessor inMemoryDlq)
            return;

        await foreach (var envelope in inMemoryDlq.PeekAsync(DefaultDlqTopic, 100, cancellationToken).ConfigureAwait(false))
        {
            if (string.Equals(envelope.OriginalEventId, SeedEventId, StringComparison.Ordinal))
                return;
        }

        inMemoryDlq.Enqueue(DefaultDlqTopic, new DlqEnvelope<object>
        {
            OriginalEventId = SeedEventId,
            OriginalEventType = "orders.failed.validation",
            OriginalTopic = "orders",
            OriginalPartition = 0,
            OriginalOffset = 1,
            RetryCount = 2,
            FailureReason = "Schema validation failed: missing required field 'customerId'.",
            LastFailureAt = DateTimeOffset.UtcNow.AddMinutes(-5),
            OriginalPayload = SeedPayload,
            OriginalHeaders = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["x-schema-subject"] = SeedSubject,
                ["x-source"] = "development-visual-seed",
            },
        });

        _logger.LogInformation("Seeded development DLQ entry {EntryId}", SeedEventId);
    }
}