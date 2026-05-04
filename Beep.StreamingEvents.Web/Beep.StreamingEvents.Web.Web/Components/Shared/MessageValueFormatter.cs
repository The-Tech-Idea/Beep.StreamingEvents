using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed record MessageValueDisplayResult(bool IsJson, string PrettyText, MarkupString HighlightedMarkup);

public static class MessageValueFormatter
{
    public static MessageValueDisplayResult Format(string? value, string? encoding)
    {
        if (string.IsNullOrWhiteSpace(value))
            return new MessageValueDisplayResult(false, string.Empty, new MarkupString(string.Empty));

        if (!ShouldFormatAsJson(value, encoding))
            return new MessageValueDisplayResult(false, value, new MarkupString(WebUtility.HtmlEncode(value)));

        try
        {
            using var document = JsonDocument.Parse(value);
            var highlighted = new StringBuilder();
            AppendElement(highlighted, document.RootElement, 0);

            var pretty = JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions
            {
                WriteIndented = true,
            });

            return new MessageValueDisplayResult(true, pretty, new MarkupString(highlighted.ToString()));
        }
        catch (JsonException)
        {
            return new MessageValueDisplayResult(false, value, new MarkupString(WebUtility.HtmlEncode(value)));
        }
    }

    private static bool ShouldFormatAsJson(string value, string? encoding)
    {
        if (string.Equals(encoding, "base64", StringComparison.OrdinalIgnoreCase))
            return false;

        if (string.Equals(encoding, "json", StringComparison.OrdinalIgnoreCase))
            return true;

        var trimmed = value.TrimStart();
        return trimmed.StartsWith('{') || trimmed.StartsWith('[');
    }

    private static void AppendElement(StringBuilder builder, JsonElement element, int indent)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                AppendObject(builder, element, indent);
                break;
            case JsonValueKind.Array:
                AppendArray(builder, element, indent);
                break;
            case JsonValueKind.String:
                AppendString(builder, element.GetString(), isPropertyName: false);
                break;
            case JsonValueKind.Number:
                AppendSpan(builder, "beep-message-json-number", WebUtility.HtmlEncode(element.GetRawText()));
                break;
            case JsonValueKind.True:
            case JsonValueKind.False:
                AppendSpan(builder, "beep-message-json-boolean", element.GetRawText());
                break;
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                AppendSpan(builder, "beep-message-json-null", "null");
                break;
        }
    }

    private static void AppendObject(StringBuilder builder, JsonElement element, int indent)
    {
        var properties = element.EnumerateObject().ToList();
        AppendSpan(builder, "beep-message-json-punctuation", "{");

        if (properties.Count == 0)
        {
            AppendSpan(builder, "beep-message-json-punctuation", "}");
            return;
        }

        builder.AppendLine();
        for (var index = 0; index < properties.Count; index++)
        {
            AppendIndent(builder, indent + 1);
            AppendString(builder, properties[index].Name, isPropertyName: true);
            AppendSpan(builder, "beep-message-json-punctuation", ": ");
            AppendElement(builder, properties[index].Value, indent + 1);
            if (index < properties.Count - 1)
                AppendSpan(builder, "beep-message-json-punctuation", ",");

            builder.AppendLine();
        }

        AppendIndent(builder, indent);
        AppendSpan(builder, "beep-message-json-punctuation", "}");
    }

    private static void AppendArray(StringBuilder builder, JsonElement element, int indent)
    {
        var items = element.EnumerateArray().ToList();
        AppendSpan(builder, "beep-message-json-punctuation", "[");

        if (items.Count == 0)
        {
            AppendSpan(builder, "beep-message-json-punctuation", "]");
            return;
        }

        builder.AppendLine();
        for (var index = 0; index < items.Count; index++)
        {
            AppendIndent(builder, indent + 1);
            AppendElement(builder, items[index], indent + 1);
            if (index < items.Count - 1)
                AppendSpan(builder, "beep-message-json-punctuation", ",");

            builder.AppendLine();
        }

        AppendIndent(builder, indent);
        AppendSpan(builder, "beep-message-json-punctuation", "]");
    }

    private static void AppendString(StringBuilder builder, string? value, bool isPropertyName)
    {
        var cssClass = isPropertyName ? "beep-message-json-key" : "beep-message-json-string";
        var encoded = WebUtility.HtmlEncode(value ?? string.Empty);
        AppendSpan(builder, cssClass, $"&quot;{encoded}&quot;");
    }

    private static void AppendIndent(StringBuilder builder, int indent)
        => builder.Append(' ', indent * 2);

    private static void AppendSpan(StringBuilder builder, string cssClass, string value)
    {
        builder.Append("<span class=\"");
        builder.Append(cssClass);
        builder.Append("\">");
        builder.Append(value);
        builder.Append("</span>");
    }
}