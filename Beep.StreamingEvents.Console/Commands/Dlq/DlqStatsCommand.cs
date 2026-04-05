using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Dlq;

/// <summary>
/// beep-stream dlq stats &lt;dlq-topic&gt; [--max N]
/// Aggregate failure-reason breakdown for a DLQ topic.
/// </summary>
internal sealed class DlqStatsCommand : AsyncCommand<DlqStatsCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<dlq-topic>")]
        [Description("The DLQ topic to analyse (e.g. payments.dlq).")]
        public string DlqTopic { get; init; } = string.Empty;

        [CommandOption("--max <n>")]
        [Description("Maximum messages to sample for stats. Default: 1000.")]
        public int MaxMessages { get; init; } = 1000;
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

        long depth = await dlq.GetDlqDepthAsync(settings.DlqTopic, cancellationToken).ConfigureAwait(false);
        if (depth == 0)
        {
            AnsiConsole.MarkupLine($"[green]DLQ topic [bold]{Markup.Escape(settings.DlqTopic)}[/] is empty — no stats to show.[/]");
            return 0;
        }

        var envelopes = new List<DlqEnvelope<object>>();
        await AnsiConsole.Status()
            .StartAsync(
                $"Sampling up to {settings.MaxMessages} messages…",
                async _ =>
                {
                    int limit = Math.Min(settings.MaxMessages, (int)Math.Min(depth, int.MaxValue));
                    await foreach (var e in dlq.PeekAsync(settings.DlqTopic, limit, cancellationToken)
                                               .ConfigureAwait(false))
                    {
                        envelopes.Add(e);
                    }
                })
            .ConfigureAwait(false);

        DlqStatsRenderer.Render(settings.DlqTopic, depth, envelopes);
        return 0;
    }
}
