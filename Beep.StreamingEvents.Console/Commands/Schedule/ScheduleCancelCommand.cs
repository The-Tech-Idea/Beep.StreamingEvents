using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Schedule;

/// <summary>beep-stream schedule cancel &lt;scheduleId&gt; [--confirm]</summary>
internal sealed class ScheduleCancelCommand : AsyncCommand<ScheduleCancelCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<scheduleId>")]
        [Description("Schedule identifier to cancel.")]
        public string ScheduleId { get; init; } = string.Empty;

        [CommandOption("--confirm")]
        [Description("Skip confirmation prompt.")]
        public bool Confirm { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (!settings.Confirm)
        {
            if (!AnsiConsole.Confirm($"Cancel scheduled message [white]{Markup.Escape(settings.ScheduleId)}[/]?", defaultValue: false))
                return 0;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.CancelScheduledMessageAsync(settings.ScheduleId).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Cancel failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓ Scheduled message '{Markup.Escape(settings.ScheduleId)}' cancelled[/]");
        return 0;
    }
}
