using System.Text.Json;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Messages;

public interface IMessageProducerDomainService
{
    MessageProducerTemplateDefinition CreateTemplate(MessageProducerTemplateKind template, string topicName);
    ProduceMessageViewModel CreateDraft(MessageProducerTemplateKind template, string topicName, string? key = null, int? partitionId = null);
    IReadOnlyList<MessageHeaderDraft> CreateHeaderDrafts(MessageProducerTemplateDefinition template);
    string GetPayloadLabel(MessageProducerTemplateKind template);
    string? ValidatePayload(MessageProducerTemplateKind template, string? value);
    bool IsJson(string? value);
    bool TryFormatJson(string? value, out string formatted);
    ProduceMessageViewModel BuildRequest(string topicName, string? key, string value, MessageProducerTemplateKind template, int? partitionId = null, IEnumerable<MessageHeaderDraft>? headers = null);
}

public enum MessageProducerTemplateKind
{
    Json,
    Text,
    Binary,
}

public sealed record MessageProducerTemplateDefinition(
    string Label,
    string HelperText,
    string ValueEncoding,
    string Value,
    IReadOnlyDictionary<string, string> Headers);

public sealed class MessageHeaderDraft
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

public sealed class MessageProducerDomainService : IMessageProducerDomainService
{
    public MessageProducerTemplateDefinition CreateTemplate(MessageProducerTemplateKind template, string topicName)
    {
        var safeTopicName = string.IsNullOrWhiteSpace(topicName) ? "messages" : topicName;

        return template switch
        {
            MessageProducerTemplateKind.Text => new MessageProducerTemplateDefinition(
                Label: "Text payload",
                HelperText: "Plain UTF-8 text. Good for smoke tests and quick broker checks.",
                ValueEncoding: "utf8",
                Value: $"Sample text message for {safeTopicName}",
                Headers: new Dictionary<string, string>
                {
                    ["content-type"] = "text/plain; charset=utf-8",
                }),
            MessageProducerTemplateKind.Binary => new MessageProducerTemplateDefinition(
                Label: "Base64 payload",
                HelperText: "Paste base64 when you want to publish binary bytes through the admin UI.",
                ValueEncoding: "base64",
                Value: "U0FNUExFLUJZVEVT",
                Headers: new Dictionary<string, string>
                {
                    ["content-type"] = "application/octet-stream",
                    ["content-transfer-encoding"] = "base64",
                }),
            _ => new MessageProducerTemplateDefinition(
                Label: "JSON payload",
                HelperText: "Structured UTF-8 JSON. The viewer will syntax-highlight this automatically.",
                ValueEncoding: "json",
                Value: JsonSerializer.Serialize(new
                {
                    topic = safeTopicName,
                    source = "admin-ui",
                    eventType = "sample.event",
                    payload = new
                    {
                        id = "sample-id",
                        status = "created",
                    }
                }, new JsonSerializerOptions { WriteIndented = true }),
                Headers: new Dictionary<string, string>
                {
                    ["content-type"] = "application/json",
                }),
        };
    }

    public ProduceMessageViewModel CreateDraft(MessageProducerTemplateKind template, string topicName, string? key = null, int? partitionId = null)
    {
        var definition = CreateTemplate(template, topicName);
        return new ProduceMessageViewModel
        {
            Topic = topicName,
            Key = key,
            PartitionId = partitionId,
            Value = definition.Value,
            ValueEncoding = definition.ValueEncoding,
        };
    }

    public IReadOnlyList<MessageHeaderDraft> CreateHeaderDrafts(MessageProducerTemplateDefinition template)
        => template.Headers
            .Select(header => new MessageHeaderDraft { Key = header.Key, Value = header.Value })
            .ToList();

    public string GetPayloadLabel(MessageProducerTemplateKind template)
        => template == MessageProducerTemplateKind.Binary ? "Base64 payload" : "Value";

    public string? ValidatePayload(MessageProducerTemplateKind template, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "Value is required.";

        if (template == MessageProducerTemplateKind.Json && !IsJson(value))
            return "JSON payload is invalid.";

        if (template == MessageProducerTemplateKind.Binary && !IsValidBase64(value))
            return "Binary payloads must be valid base64.";

        return null;
    }

    public bool IsJson(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        try
        {
            using var _ = JsonDocument.Parse(value);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public bool TryFormatJson(string? value, out string formatted)
    {
        formatted = value ?? string.Empty;
        if (!IsJson(value))
            return false;

        using var document = JsonDocument.Parse(value!);
        formatted = JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions { WriteIndented = true });
        return true;
    }

    public ProduceMessageViewModel BuildRequest(string topicName, string? key, string value, MessageProducerTemplateKind template, int? partitionId = null, IEnumerable<MessageHeaderDraft>? headers = null)
        => new()
        {
            Topic = topicName,
            Key = string.IsNullOrWhiteSpace(key) ? null : key.Trim(),
            PartitionId = partitionId,
            Value = value,
            ValueEncoding = CreateTemplate(template, topicName).ValueEncoding,
            Headers = BuildHeaders(headers),
        };

    private static Dictionary<string, string> BuildHeaders(IEnumerable<MessageHeaderDraft>? headers)
    {
        if (headers is null)
            return [];

        return headers
            .Where(header => !string.IsNullOrWhiteSpace(header.Key))
            .GroupBy(header => header.Key.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Last().Value);
    }

    private static bool IsValidBase64(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        try
        {
            _ = Convert.FromBase64String(value);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}