using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console;

/// <summary>
/// Formats <see cref="StoredMessage"/> objects as raw, NDJSON, hex-dump,
/// or as a Spectre.Console table row.
/// </summary>
public static class MessageRenderer
{
    private const int PayloadPreview = 120;

    // ── Line-mode formatters ──────────────────────────────────────────────────

    public static void RenderRaw(StoredMessage msg, int partition)
    {
        var text = System.Text.Encoding.UTF8.GetString(msg.Value ?? Array.Empty<byte>());
        AnsiConsole.WriteLine(text);
    }

    public static void RenderJson(StoredMessage msg, int partition)
    {
        var payload = System.Text.Encoding.UTF8.GetString(msg.Value ?? Array.Empty<byte>());
        var envelope = new
        {
            offset    = msg.Offset,
            partition,
            key       = msg.Key,
            eventId   = msg.EventId,
            eventType = msg.EventType,
            timestamp = msg.Timestamp.ToString("O"),
            headers   = msg.Headers,
            payload
        };
        AnsiConsole.WriteLine(System.Text.Json.JsonSerializer.Serialize(envelope));
    }

    public static void RenderHex(StoredMessage msg, int partition)
    {
        var bytes = msg.Value ?? Array.Empty<byte>();
        AnsiConsole.MarkupLine($"[grey]Offset {msg.Offset}  Partition {partition}  {bytes.Length} bytes[/]");
        for (int i = 0; i < bytes.Length; i += 16)
        {
            var chunk = bytes.AsSpan(i, Math.Min(16, bytes.Length - i));
            var hex   = string.Join(" ", chunk.ToArray().Select(b => b.ToString("X2")));
            var ascii = new string(chunk.ToArray()
                .Select(b => b is >= 32 and < 127 ? (char)b : '.').ToArray());
            AnsiConsole.WriteLine($"{i:X8}  {hex,-48}  |{ascii}|");
        }
    }

    // ── Table mode ────────────────────────────────────────────────────────────

    public static Table CreateMessageTable() =>
        new Table()
            .Border(TableBorder.Rounded)
            .AddColumn(new TableColumn("[bold]Offset[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Part[/]").Centered())
            .AddColumn(new TableColumn("[bold]Key[/]"))
            .AddColumn(new TableColumn("[bold]Timestamp[/]"))
            .AddColumn(new TableColumn("[bold]EventType[/]"))
            .AddColumn(new TableColumn("[bold]Payload[/]"));

    public static string[] BuildTableRow(StoredMessage msg, int partition)
    {
        var raw = System.Text.Encoding.UTF8.GetString(msg.Value ?? Array.Empty<byte>());
        var payload = raw.Length > PayloadPreview ? raw[..PayloadPreview] + "\u2026" : raw;

        return new[]
        {
            msg.Offset.ToString(),
            partition.ToString(),
            msg.Key ?? "-",
            msg.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"),
            msg.EventType ?? "-",
            payload
        };
    }
}
