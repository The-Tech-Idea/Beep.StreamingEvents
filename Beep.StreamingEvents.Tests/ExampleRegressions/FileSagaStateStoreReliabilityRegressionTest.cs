using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileSagaStateStoreReliabilityRegressionTest
{
    [Fact]
    public async Task ListByStatusAsync_CorruptDocument_IsLogged_AndValidSagasStillReturned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileSagaStateStore<TestSagaState>>();
            var store = new FileSagaStateStore<TestSagaState>(root, logger: logger);
            var saga = CreateSagaInstance("saga-running", SagaStatus.Running, "order-1");

            await store.SaveAsync(saga, expectedVersion: -1);
            await WriteSagaFileAsync(root, "broken.json", "{not-json");

            var instances = new List<SagaInstance<TestSagaState>>();
            await foreach (var instance in store.ListByStatusAsync(SagaStatus.Running))
                instances.Add(instance);

            var result = Assert.Single(instances);
            Assert.Equal(saga.SagaId, result.SagaId);
            Assert.Equal("order-1", result.State.OrderId);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("list by status", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt saga document", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("broken.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task LoadAsync_InvalidPersistedState_IsLogged_AndReturnsNull()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileSagaStateStore<TestSagaState>>();
            var store = new FileSagaStateStore<TestSagaState>(root, logger: logger);
            var saga = CreateSagaInstance("saga-load", SagaStatus.Running, "order-seed");

            await store.SaveAsync(saga, expectedVersion: -1);
            await OverwriteSingleSagaFileAsync(
                root,
                $$"""
                {
                  "SagaId": "{{saga.SagaId}}",
                  "SagaName": "{{saga.SagaName}}",
                  "Status": {{(int)saga.Status}},
                  "StateJson": "{bad-json",
                  "CurrentStepIndex": {{saga.CurrentStepIndex}},
                  "StartedAt": "{{saga.StartedAt:O}}",
                  "LastUpdatedAt": "{{saga.LastUpdatedAt:O}}",
                  "CompletedAt": null,
                  "FailureReason": null,
                  "CorrelationId": "{{saga.CorrelationId}}",
                  "Version": {{saga.Version}}
                }
                """);

            var loaded = await store.LoadAsync(saga.SagaId);

            Assert.Null(loaded);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("load", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt saga record", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAsync_CorruptExistingState_IsLogged_AndOverwritesWhenExpectedVersionIsNew()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileSagaStateStore<TestSagaState>>();
            var store = new FileSagaStateStore<TestSagaState>(root, logger: logger);
            var seeded = CreateSagaInstance("saga-save", SagaStatus.Running, "order-seed");

            await store.SaveAsync(seeded, expectedVersion: -1);
            await OverwriteSingleSagaFileAsync(
                root,
                $$"""
                {
                  "SagaId": "{{seeded.SagaId}}",
                  "SagaName": "{{seeded.SagaName}}",
                  "Status": {{(int)seeded.Status}},
                  "StateJson": "{bad-json",
                  "CurrentStepIndex": {{seeded.CurrentStepIndex}},
                  "StartedAt": "{{seeded.StartedAt:O}}",
                  "LastUpdatedAt": "{{seeded.LastUpdatedAt:O}}",
                  "CompletedAt": null,
                  "FailureReason": null,
                  "CorrelationId": "{{seeded.CorrelationId}}",
                  "Version": 7
                }
                """);

            var replacement = CreateSagaInstance(seeded.SagaId, SagaStatus.Running, "order-replacement");
            await store.SaveAsync(replacement, expectedVersion: -1);

            var loaded = await store.LoadAsync(seeded.SagaId);

            Assert.NotNull(loaded);
            Assert.Equal("order-replacement", loaded!.State.OrderId);
            Assert.Equal(replacement.Version, loaded.Version);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("save", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt saga record", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static SagaInstance<TestSagaState> CreateSagaInstance(string sagaId, SagaStatus status, string orderId)
    {
        var now = DateTimeOffset.UtcNow;
        return new SagaInstance<TestSagaState>
        {
            SagaId = sagaId,
            SagaName = "TestSaga",
            Status = status,
            State = new TestSagaState { OrderId = orderId },
            CurrentStepIndex = 0,
            StartedAt = now,
            LastUpdatedAt = now,
            CorrelationId = $"corr-{sagaId}",
            Version = 0
        };
    }

    private static async Task WriteSagaFileAsync(string root, string fileName, string content)
    {
        var dir = Path.Combine(root, "sagas");
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, fileName), content);
    }

    private static async Task OverwriteSingleSagaFileAsync(string root, string content)
    {
        var dir = Path.Combine(root, "sagas");
        var path = Assert.Single(Directory.GetFiles(dir, "*.json"));
        await File.WriteAllTextAsync(path, content);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-file-saga-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}