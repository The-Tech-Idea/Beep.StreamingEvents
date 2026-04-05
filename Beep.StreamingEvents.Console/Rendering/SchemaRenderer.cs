using Spectre.Console;
using Spectre.Console.Rendering;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

/// <summary>
/// Renders schema registry information via Spectre.Console.
/// </summary>
public static class SchemaRenderer
{
    // ── Schema entry display ─────────────────────────────────────────────────

    /// <summary>Renders a full, syntax-highlighted view of a <see cref="SchemaEntry"/>.</summary>
    public static void Render(SchemaEntry entry)
    {
        AnsiConsole.Write(new Rule($"[bold cyan]{Markup.Escape(entry.Subject)}[/] v{entry.Version}")
            .LeftJustified());

        var grid = new Grid();
        grid.AddColumn(new GridColumn().Width(18));
        grid.AddColumn();

        grid.AddRow("[grey]Schema ID:[/]",  $"[white]{entry.SchemaId}[/]");
        grid.AddRow("[grey]Subject:[/]",    $"[white]{Markup.Escape(entry.Subject)}[/]");
        grid.AddRow("[grey]Version:[/]",    $"[white]{entry.Version}[/]");
        grid.AddRow("[grey]Format:[/]",     FormatBadge(entry.Format));
        grid.AddRow("[grey]Registered:[/]", $"[white]{entry.RegisteredAt:yyyy-MM-dd HH:mm:ss} UTC[/]");

        AnsiConsole.Write(grid);
        AnsiConsole.WriteLine();

        AnsiConsole.Write(new Rule("[grey]Schema Definition[/]").LeftJustified());
        AnsiConsole.Write(ColorizeSchema(entry.SchemaDefinition, entry.Format));
        AnsiConsole.WriteLine();
    }

    /// <summary>One-line summary of a <see cref="SchemaEntry"/> for use in tables.</summary>
    public static string RenderCompactLine(SchemaEntry entry)
        => $"[white]{Markup.Escape(entry.Subject)}[/] {FormatBadge(entry.Format)} v{entry.Version} " +
           $"[grey]id={entry.SchemaId} @ {entry.RegisteredAt:MM-dd HH:mm}[/]";

    // ── Compatibility / validation result display ────────────────────────────

    public static void RenderCompatResult(SchemaValidationResult result, string subject = "")
    {
        if (result.IsCompatible)
        {
            AnsiConsole.MarkupLine(
                $"[bold green]✔ Compatible[/]  mode=[cyan]{result.Mode}[/]" +
                (subject.Length > 0 ? $"  subject=[white]{Markup.Escape(subject)}[/]" : ""));
        }
        else
        {
            AnsiConsole.MarkupLine(
                $"[bold red]✘ Incompatible[/]  mode=[cyan]{result.Mode}[/]" +
                (subject.Length > 0 ? $"  subject=[white]{Markup.Escape(subject)}[/]" : ""));

            foreach (var v in result.Violations)
                AnsiConsole.MarkupLine($"  [red]•[/] {Markup.Escape(v)}");
        }
    }

    public static void RenderValidationResult(SchemaValidator.ValidationResult result)
    {
        if (result.IsValid)
        {
            AnsiConsole.MarkupLine("[bold green]✔ Payload is valid[/]");
        }
        else
        {
            AnsiConsole.MarkupLine($"[bold red]✘ Payload validation failed — {result.Errors.Count} error(s)[/]");
            foreach (var e in result.Errors)
                AnsiConsole.MarkupLine($"  [red]•[/] {Markup.Escape(e)}");
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static string FormatBadge(StreamSchemaFormat format) => format switch
    {
        StreamSchemaFormat.Json        => "[bold blue]JSON[/]",
        StreamSchemaFormat.Avro        => "[bold yellow]AVRO[/]",
        StreamSchemaFormat.Protobuf    => "[bold magenta]PROTO[/]",
        StreamSchemaFormat.MessagePack => "[bold orange3]MSGPACK[/]",
        _                              => $"[grey]{format}[/]"
    };

    /// <summary>
    /// Returns a colourised <see cref="Markup"/> instance for the given schema text.
    /// For JSON and Avro the output uses colour-coded tokens; for others a plain panel is used.
    /// </summary>
    private static IRenderable ColorizeSchema(string schema, StreamSchemaFormat format)
    {
        if (format is StreamSchemaFormat.Json or StreamSchemaFormat.Avro)
            return new Panel(ColourizeJson(schema))
            {
                Border      = BoxBorder.Rounded,
                BorderStyle = new Style(Color.Grey),
                Padding     = new Padding(1, 0)
            };

        return new Panel(new Markup(Markup.Escape(schema)))
        {
            Border      = BoxBorder.Rounded,
            BorderStyle = new Style(Color.Grey),
            Padding     = new Padding(1, 0)
        };
    }

    /// <summary>
    /// Lightweight JSON colouriser that tokenises the raw text line-by-line.
    /// Not a full parser — handles common pretty-printed JSON and AVSC shapes.
    /// </summary>
    private static Markup ColourizeJson(string json)
    {
        var sb = new System.Text.StringBuilder();

        foreach (var line in json.ReplaceLineEndings("\n").Split('\n'))
        {
            // Process each character of the line
            int i = 0;
            while (i < line.Length)
            {
                char ch = line[i];

                // String token
                if (ch == '"')
                {
                    int start = i;
                    i++;
                    bool escaped = false;
                    while (i < line.Length)
                    {
                        if (!escaped && line[i] == '"') { i++; break; }
                        escaped = !escaped && line[i] == '\\';
                        i++;
                    }
                    var token = line[start..i];

                    // Heuristic: a string followed by ':' (possibly spaces) is a key
                    int peek = i;
                    while (peek < line.Length && line[peek] == ' ') peek++;
                    bool isKey = peek < line.Length && line[peek] == ':';

                    if (isKey)
                        sb.Append($"[yellow]{Markup.Escape(token)}[/]");
                    else
                        sb.Append($"[green]{Markup.Escape(token)}[/]");

                    continue;
                }

                // Number token
                if (char.IsDigit(ch) || (ch == '-' && i + 1 < line.Length && char.IsDigit(line[i + 1])))
                {
                    int start = i++;
                    while (i < line.Length && (char.IsDigit(line[i]) || line[i] == '.' || line[i] == 'e' || line[i] == 'E' || line[i] == '+' || line[i] == '-'))
                        i++;
                    sb.Append($"[cyan]{Markup.Escape(line[start..i])}[/]");
                    continue;
                }

                // Boolean / null tokens
                if (i < line.Length)
                {
                    foreach (var kw in new[] { "true", "false", "null" })
                    {
                        if (line.AsSpan(i).StartsWith(kw.AsSpan(),
                                StringComparison.Ordinal)
                            && (i + kw.Length >= line.Length || !char.IsLetterOrDigit(line[i + kw.Length])))
                        {
                            sb.Append($"[aqua]{kw}[/]");
                            i += kw.Length;
                            goto nextChar;
                        }
                    }
                }

                // Structural characters
                if (ch is '{' or '}' or '[' or ']')
                    sb.Append($"[grey]{Markup.Escape(ch.ToString())}[/]");
                else if (ch is ':' or ',')
                    sb.Append($"[grey]{Markup.Escape(ch.ToString())}[/]");
                else
                    sb.Append(Markup.Escape(ch.ToString()));

                i++;
                nextChar:;
            }
            sb.AppendLine();
        }

        return new Markup(sb.ToString());
    }
}
