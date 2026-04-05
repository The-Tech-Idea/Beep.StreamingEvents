using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.ConsumerGroup;

/// <summary>
/// beep-stream cg seek &lt;group&gt; &lt;topic&gt; --partition n --offset n
/// Fine-grained single-partition offset seek.
/// </summary>
internal sealed class CgSeekCommand : AsyncCommand<CgSeekCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<group>")]
        [Description("Consumer group ID.")]
        public string Group { get; init; } = string.Empty;

        [CommandArgument(1, "<topic>")]
        [Description("Topic name.")]
        public string Topic { get; init; } = string.Empty;

        [CommandOption("--partition <n>")]
        [Description("Partition index to seek.")]
        public int Partition { get; init; }

        [CommandOption("--offset <n>")]
        [Description("Target absolute offset.")]
        public long Offset { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.Group) || string.IsNullOrWhiteSpace(settings.Topic))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] <group> and <topic> are required.");
            return 1;
        }

        var storage = PlatformHost.Services.GetService<IStreamStorageProvider>();
        if (storage == null)
        {
            AnsiConsole.MarkupLine("[yellow]Storage provider unavailable.[/]");
            return 1;
        }

        var before = await storage
            .GetCommittedOffsetAsync(settings.Group, settings.Topic, settings.Partition, cancellationToken)
            .ConfigureAwait(false);

        var hwm = await storage
            .GetLatestOffsetAsync(settings.Topic, settings.Partition, cancellationToken)
            .ConfigureAwait(false);

        if (settings.Offset < 0 || settings.Offset > hwm)
        {
            AnsiConsole.MarkupLine(
                $"[red]Error:[/] Offset {settings.Offset} is out of range [0, {hwm}] for {Markup.Escape(settings.Topic)}[{settings.Partition}].");
            return 1;
        }

        await storage
            .CommitOffsetAsync(settings.Group, settings.Topic, settings.Partition, settings.Offset, cancellationToken)
            .ConfigureAwait(false);

        AnsiConsole.MarkupLine(
            $"[green]✓[/] Seeked [bold]{Markup.Escape(settings.Group)}[/] / " +
            $"[bold]{Markup.Escape(settings.Topic)}[/][{settings.Partition}]: " +
            $"{(before < 0 ? "—" : before.ToString())} → [bold]{settings.Offset}[/]  " +
            $"(HWM: {hwm})");
        return 0;
    }
}
