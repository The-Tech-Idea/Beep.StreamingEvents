using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileSchemaRegistryReliabilityRegressionTest
{
    private const string Subject = "orders-value";
    private const string ValidSchema = "{\"type\":\"object\",\"properties\":{\"id\":{\"type\":\"string\"}},\"required\":[\"id\"]}";

    [Fact]
    public async Task GetLatestSchemaAsync_CorruptLatestDocument_IsLogged_AndFallsBackToPreviousVersion()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileSchemaRegistry>();
            var registry = new FileSchemaRegistry(root, logger);

            var registered = await registry.RegisterSchemaAsync(Subject, ValidSchema, StreamSchemaFormat.Json);
            await File.WriteAllTextAsync(
                Path.Combine(root, "schemas", Subject, "000002.json"),
                "{not-json");

            var latest = await registry.GetLatestSchemaAsync(Subject);

            Assert.NotNull(latest);
            Assert.Equal(registered.Version, latest!.Version);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("skipped corrupt schema document", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("000002.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task CheckCompatibilityAsync_InvalidCandidateJson_IsLogged_AndRejected()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileSchemaRegistry>();
            var registry = new FileSchemaRegistry(root, logger);
            await registry.RegisterSchemaAsync(Subject, ValidSchema, StreamSchemaFormat.Json);

            var result = await registry.CheckCompatibilityAsync(
                Subject,
                "{bad-json",
                SchemaRegistryCompatibilityMode.Backward);

            Assert.False(result.IsCompatible);
            Assert.Contains(result.Violations, violation =>
                violation.Contains("candidate schema", StringComparison.OrdinalIgnoreCase) &&
                violation.Contains("not valid JSON", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("invalid candidate schema json", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains(Subject, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-schema-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}