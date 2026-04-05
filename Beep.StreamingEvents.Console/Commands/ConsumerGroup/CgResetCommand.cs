using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.ConsumerGroup;

/// <summary>
/// beep-stream cg reset &lt;group&gt; &lt;topic&gt; [--to earliest|latest|offset-N] [--confirm]
/// Bulk-resets committed offsets for every partition of the specified topic.
/// </summary>
internal sealed class CgResetCommand : AsyncCommand<CgResetCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<group>")]
        [Description("Consumer group ID.")]
        public string Group { get; init; } = string.Empty;

        [CommandArgument(1, "<topic>")]
        [Description("Topic to reset offsets for.")]
        public string Topic { get; init; } = string.Empty;

        [CommandOption("--to <value>")]
        [Description("Target: earliest | latest | offset-<n>")]
        public string To { get; init; } = "latest";

        [CommandOption("--confirm")]
        [Description("Skip interactive confirmation.")]
        public bool Confirm { get; init; }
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

        // Parse target
        string target;
        long? offset = null;

        if (settings.To.Equals("earliest", StringComparison.OrdinalIgnoreCase))
        {
            target = "Earliest";
        }
        else if (settings.To.Equals("latest", StringComparison.OrdinalIgnoreCase))
        {
            target = "Latest";
        }
        else if (settings.To.StartsWith("offset-", StringComparison.OrdinalIgnoreCase) &&
                 long.TryParse(settings.To["offset-".Length..], out var exact))
        {
            target = "SpecificOffset";
            offset = exact;
        }
        else
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] Unrecognised target '{Markup.Escape(settings.To)}'. Use earliest, latest, or offset-<n>.");
            return 1;
        }

        if (!settings.Confirm)
        {
            var ok = AnsiConsole.Confirm(
                $"Reset offsets for group [bold]{Markup.Escape(settings.Group)}[/] / topic [bold]{Markup.Escape(settings.Topic)}[/] to [bold]{Markup.Escape(settings.To)}[/]?",
                defaultValue: false);
            if (!ok) { AnsiConsole.MarkupLine("[grey]Aborted.[/]"); return 0; }
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var vm = new ResetOffsetViewModel
        {
            GroupId = settings.Group,
            Topic   = settings.Topic,
            Target  = target,
            Offset  = offset
        };

        var result = await admin.ResetOffsetAsync(vm, cancellationToken).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Reset failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine(
            $"[green]✓[/] Reset complete for [bold]{Markup.Escape(settings.Group)}[/] / [bold]{Markup.Escape(settings.Topic)}[/] → {Markup.Escape(settings.To)}.");
        return 0;
    }
}
