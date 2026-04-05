using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Dlq;

/// <summary>
/// beep-stream dlq replay &lt;dlq-topic&gt; [--target &lt;topic&gt;] [--max N] [--dry-run] [--reset-retries]
/// Re-produce DLQ messages back to the original or an alternate topic.
/// </summary>
internal sealed class DlqReplayCommand : AsyncCommand<DlqReplayCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<dlq-topic>")]
        [Description("The DLQ topic to replay (e.g. payments.dlq).")]
        public string DlqTopic { get; init; } = string.Empty;

        [CommandOption("--target <topic>")]
        [Description("Override destination topic. Omit to retry the original topic.")]
        public string? TargetTopic { get; init; }

        [CommandOption("--max <n>")]
        [Description("Maximum number of messages to replay. Default: 100.")]
        public int MaxMessages { get; init; } = 100;

        [CommandOption("--dry-run")]
        [Description("Report what would be replayed without actually sending.")]
        public bool DryRun { get; init; }

        [CommandOption("--reset-retries")]
        [Description("Reset retry counter to zero on each replayed message.")]
        public bool ResetRetries { get; init; }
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

        var mode = settings.DryRun
            ? DlqReprocessMode.DryRun
            : string.IsNullOrEmpty(settings.TargetTopic)
                ? DlqReprocessMode.RetryOriginalTopic
                : DlqReprocessMode.SendToAlternateTopic;

        string displayTarget = settings.TargetTopic
            ?? (settings.DlqTopic.EndsWith(".dlq", StringComparison.OrdinalIgnoreCase)
                ? settings.DlqTopic[..^4]
                : settings.DlqTopic);

        AnsiConsole.MarkupLine(settings.DryRun
            ? $"[yellow]DRY RUN[/] — no messages will be sent to [cyan]{Markup.Escape(displayTarget)}[/]"
            : $"Replaying up to [bold]{settings.MaxMessages}[/] messages to [cyan]{Markup.Escape(displayTarget)}[/]");

        var request = new DlqReprocessRequest
        {
            DlqTopicName    = settings.DlqTopic,
            TargetTopicName = settings.TargetTopic,
            MaxMessages     = settings.MaxMessages,
            Mode            = mode,
            ResetRetryCount = settings.ResetRetries
        };

        DlqReprocessResult? result = null;

        await DlqReplayProgressRenderer.RunAsync(
            dlqTopic:    settings.DlqTopic,
            targetTopic: displayTarget,
            maxMessages: settings.MaxMessages,
            work: async updateDisplay =>
            {
                // The in-memory reprocessor runs atomically, so we call once and report final result.
                result = await dlq.ReprocessAsync(request, cancellationToken).ConfigureAwait(false);
                updateDisplay(result.Reprocessed, result.Skipped, result.Failed,
                    result.Reprocessed + result.Skipped + result.Failed);
                return result;
            },
            ct: cancellationToken).ConfigureAwait(false);

        if (result == null) return 1;

        if (settings.DryRun && result.DryRunMessages != null)
        {
            AnsiConsole.MarkupLine("\n[bold]Dry-run messages:[/]");
            foreach (var msg in result.DryRunMessages)
                AnsiConsole.MarkupLine($"  [grey]{Markup.Escape(msg)}[/]");
        }

        AnsiConsole.MarkupLine(result.Failed == 0
            ? "[green]Replay completed successfully.[/]"
            : $"[yellow]Replay finished with {result.Failed} failure(s). Check logs for details.[/]");

        return result.Failed == 0 ? 0 : 1;
    }
}
