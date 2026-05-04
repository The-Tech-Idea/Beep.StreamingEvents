using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public static class TableExportHelpers
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
    };

    public static string ToCsv<T>(IEnumerable<T> rows, IEnumerable<TableExportColumn<T>> columns)
    {
        var exportColumns = columns.ToArray();
        var builder = new StringBuilder();

        builder.AppendLine(string.Join(",", exportColumns.Select(column => EscapeCsv(column.Header))));

        foreach (var row in rows)
        {
            builder.AppendLine(string.Join(",", exportColumns.Select(column => EscapeCsv(column.Value(row)))));
        }

        return builder.ToString();
    }

    public static string ToJson<T>(IEnumerable<T> rows, IEnumerable<TableExportColumn<T>> columns)
    {
        var exportColumns = columns.ToArray();
        var records = rows
            .Select(row => exportColumns.ToDictionary(
                column => column.Header,
                column => column.Value(row)))
            .ToArray();

        return JsonSerializer.Serialize(records, _jsonOptions);
    }

    public static string ToJson<T>(T value) =>
        JsonSerializer.Serialize(value, _jsonOptions);

    public static string BuildFileName(string baseName, string extension, DateTimeOffset? timestamp = null)
    {
        var normalizedBaseName = NormalizeFileSegment(baseName);
        var normalizedExtension = NormalizeFileSegment(extension.TrimStart('.'));
        var suffix = (timestamp ?? DateTimeOffset.UtcNow).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

        return $"{normalizedBaseName}-{suffix}.{normalizedExtension}";
    }

    private static string EscapeCsv(object? value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        if (!text.Contains(',') && !text.Contains('"') && !text.Contains('\r') && !text.Contains('\n'))
            return text;

        return $"\"{text.Replace("\"", "\"\"")}\"";
    }

    private static string NormalizeFileSegment(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "export";

        var builder = new StringBuilder(value.Length);
        var previousWasSeparator = false;

        foreach (var character in value.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(character);
                previousWasSeparator = false;
                continue;
            }

            if (previousWasSeparator)
                continue;

            builder.Append('-');
            previousWasSeparator = true;
        }

        return builder.ToString().Trim('-') switch
        {
            { Length: > 0 } normalized => normalized,
            _ => "export",
        };
    }
}

public readonly record struct TableExportColumn<T>(string Header, Func<T, object?> Value);