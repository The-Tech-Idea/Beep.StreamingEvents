using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Dlq;

/// <summary>
/// beep-stream dlq inspect &lt;dlq-topic&gt; [--no-interactive] [--page N] [--page-size N]
/// Browse DLQ messages paginated, with optional interactive navigation.
/// </summary>
internal sealed class DlqInspectCommand : AsyncCommand<DlqInspectCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<dlq-topic>")]
        [Description("The DLQ topic to inspect (e.g. payments.dlq).")]
        public string DlqTopic { get; init; } = string.Empty;

        [CommandOption("--no-interactive")]
        [Description("Print all pages without prompting for navigation.")]
        public bool NoInteractive { get; init; }

        [CommandOption("--page <n>")]
        [Description("Start at this page (1-based). Default: 1.")]
        public int StartPage { get; init; } = 1;

        [CommandOption("--page-size <n>")]
        [Description("Entries per page. Default: 20.")]
        public int PageSize { get; init; } = DlqInspectRenderer.PageSize;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.DlqTopic))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] <dlq-topic> is required.");
            return 1;
        }

        var dlq = PlatformHost.Services.GetService<IDlqReprocessor>();
        if (dlq == null)
        {
            AnsiConsole.MarkupLine("[red]DLQ reprocessor service unavailable.[/]");
            return 1;
        }

        int pageSize = Math.Max(1, settings.PageSize);
        long depth   = await dlq.GetDlqDepthAsync(settings.DlqTopic, cancellationToken).ConfigureAwait(false);

        if (depth == 0)
        {
            AnsiConsole.MarkupLine($"[green]DLQ topic [bold]{Markup.Escape(settings.DlqTopic)}[/] is empty.[/]");
            return 0;
        }

        // Fetch all (up to 1000) so we can slice locally — avoids repeated peek calls
        var allEntries = new List<DlqEnvelope<object>>();
        await foreach (var e in dlq.PeekAsync(settings.DlqTopic, Math.Min((int)depth, 1000), cancellationToken)
                                   .ConfigureAwait(false))
        {
            allEntries.Add(e);
        }

        int totalPages = (int)Math.Ceiling((double)allEntries.Count / pageSize);
        int page       = Math.Clamp(settings.StartPage, 1, totalPages);

        if (settings.NoInteractive)
        {
            for (int p = 1; p <= totalPages; p++)
            {
                var slice = allEntries.Skip((p - 1) * pageSize).Take(pageSize).ToList();
                AnsiConsole.Write(DlqInspectRenderer.BuildPage(settings.DlqTopic, slice, p, totalPages));
            }
            return 0;
        }

        // ── Interactive loop ──────────────────────────────────────────────────
        while (true)
        {
            AnsiConsole.Clear();
            var slice = allEntries.Skip((page - 1) * pageSize).Take(pageSize).ToList();
            AnsiConsole.Write(DlqInspectRenderer.BuildPage(settings.DlqTopic, slice, page, totalPages));
            DlqInspectRenderer.PrintNavigation(page, totalPages);

            var line = System.Console.ReadLine()?.Trim() ?? "q";
            if (line.Equals("q", StringComparison.OrdinalIgnoreCase))
                break;

            if (line.Equals("n", StringComparison.OrdinalIgnoreCase) && page < totalPages)
                page++;
            else if (line.Equals("p", StringComparison.OrdinalIgnoreCase) && page > 1)
                page--;
            else if (line.StartsWith("r ", StringComparison.OrdinalIgnoreCase))
            {
                // replay a specific entry by 1-based global index
                var replayDlq = PlatformHost.Services.GetService<IDeadLetterWriter>();
                if (replayDlq == null) { AnsiConsole.MarkupLine("[red]IDeadLetterWriter unavailable.[/]"); continue; }
                if (int.TryParse(line[2..].Trim(), out int idx) && idx >= 1 && idx <= allEntries.Count)
                {
                    var target = allEntries[idx - 1];
                    AnsiConsole.MarkupLine($"[yellow]Replaying entry #{idx}…[/]");
                    await replayDlq.ReplayAsync(target.OriginalEventId, cancellationToken).ConfigureAwait(false);
                    AnsiConsole.MarkupLine("[green]Replay submitted.[/] Press Enter.");
                    System.Console.ReadLine();
                }
                else
                {
                    AnsiConsole.MarkupLine($"[red]Invalid replay index.[/] Valid range: 1–{allEntries.Count}");
                    System.Console.ReadLine();
                }
            }
        }

        return 0;
    }
}
