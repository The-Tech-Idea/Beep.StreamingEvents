namespace Beep.StreamingEvents.Web.Web.Services.UX;

public record ConfigurationTemplate
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Difficulty { get; init; } = "beginner";
    public Dictionary<string, object> Defaults { get; init; } = new();
}

public interface ITemplateService
{
    IEnumerable<ConfigurationTemplate> GetTemplates(string category);
    ConfigurationTemplate? GetTemplate(string id);
    Task<Dictionary<string, object>> ApplyTemplateAsync(string templateId, Dictionary<string, object> overrides, CancellationToken ct = default);
}

public sealed class TemplateService : ITemplateService
{
    private readonly Dictionary<string, ConfigurationTemplate> _templates = new();

    public TemplateService() => LoadDefaultTemplates();

    public IEnumerable<ConfigurationTemplate> GetTemplates(string category) =>
        string.IsNullOrEmpty(category)
            ? _templates.Values
            : _templates.Values.Where(t => t.Category.Equals(category, StringComparison.OrdinalIgnoreCase));

    public ConfigurationTemplate? GetTemplate(string id) =>
        _templates.TryGetValue(id, out var template) ? template : null;

    public async Task<Dictionary<string, object>> ApplyTemplateAsync(string templateId, Dictionary<string, object> overrides, CancellationToken ct = default)
    {
        var template = GetTemplate(templateId)
            ?? throw new InvalidOperationException($"Template '{templateId}' not found.");

        var result = new Dictionary<string, object>(template.Defaults);
        foreach (var (key, value) in overrides)
            result[key] = value;

        return await Task.FromResult(result).ConfigureAwait(false);
    }

    private void LoadDefaultTemplates()
    {
        var templates = new[]
        {
            new ConfigurationTemplate
            {
                Id = "simple-event-topic",
                Name = "Simple Event Topic",
                Category = "topic",
                Description = "Single partition, 7-day retention, no schema validation. Ideal for basic event logging.",
                Difficulty = "beginner",
                Defaults = new Dictionary<string, object>
                {
                    ["Partitions"] = 1,
                    ["RetentionDays"] = 7,
                    ["EnableSchemaValidation"] = false,
                    ["EnableDlq"] = false
                }
            },
            new ConfigurationTemplate
            {
                Id = "order-processing-topic",
                Name = "Order Processing Topic",
                Category = "topic",
                Description = "4 partitions, schema validation enabled, DLQ for failed messages. Designed for order processing pipelines.",
                Difficulty = "intermediate",
                Defaults = new Dictionary<string, object>
                {
                    ["Partitions"] = 4,
                    ["RetentionDays"] = 30,
                    ["EnableSchemaValidation"] = true,
                    ["EnableDlq"] = true
                }
            },
            new ConfigurationTemplate
            {
                Id = "iot-data-stream",
                Name = "IoT Data Stream",
                Category = "topic",
                Description = "8 partitions, 30-day retention, high throughput. Built for IoT sensor data ingestion.",
                Difficulty = "intermediate",
                Defaults = new Dictionary<string, object>
                {
                    ["Partitions"] = 8,
                    ["RetentionDays"] = 30,
                    ["EnableSchemaValidation"] = false,
                    ["EnableDlq"] = true
                }
            },
            new ConfigurationTemplate
            {
                Id = "simple-consumer",
                Name = "Simple Consumer",
                Category = "consumer",
                Description = "Auto-offset reset to latest, process all partitions. Good for monitoring and analytics.",
                Difficulty = "beginner",
                Defaults = new Dictionary<string, object>
                {
                    ["AutoOffsetReset"] = "latest",
                    ["ProcessAllPartitions"] = true,
                    ["EnableExactlyOnce"] = false
                }
            },
            new ConfigurationTemplate
            {
                Id = "file-source-connector",
                Name = "File Source Connector",
                Category = "connector",
                Description = "Reads lines from a file and publishes each line as a message to a topic.",
                Difficulty = "beginner",
                Defaults = new Dictionary<string, object>
                {
                    ["ConnectorType"] = "source",
                    ["SourceType"] = "file",
                    ["BatchSize"] = 100
                }
            }
        };

        foreach (var template in templates)
            _templates[template.Id] = template;
    }
}
