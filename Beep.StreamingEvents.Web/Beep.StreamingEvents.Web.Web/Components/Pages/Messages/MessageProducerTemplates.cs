using System.Text.Json;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Messages;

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

public static class MessageProducerTemplates
{
    public static MessageProducerTemplateDefinition Create(MessageProducerTemplateKind template, string topicName)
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

    public static bool IsValidJson(string? value)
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

    public static bool IsValidBase64(string? value)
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