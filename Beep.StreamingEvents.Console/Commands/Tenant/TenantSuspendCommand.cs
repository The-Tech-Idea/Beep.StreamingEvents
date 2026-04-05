using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Tenant;

/// <summary>
/// beep-stream tenant suspend &lt;tenantId&gt; [--reason ...] [--confirm]
/// Suspends a tenant, preventing produce/consume operations.
/// </summary>
internal sealed class TenantSuspendCommand : AsyncCommand<TenantSuspendCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<tenantId>")]
        public string TenantId { get; init; } = string.Empty;

        [CommandOption("--reason <text>")]
        public string Reason { get; init; } = "Suspended by CLI operator";

        [CommandOption("--confirm")]
        public bool Confirm { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        // Pre-check current state via detail query
        var detail = await admin.GetTenantDetailAsync(settings.TenantId, cancellationToken);
        if (!detail.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(detail.ErrorMessage ?? "Tenant not found.")}[/]");
            return 1;
        }

        if (detail.Value!.Status == "Suspended")
        {
            AnsiConsole.MarkupLine($"[yellow]Tenant '{Markup.Escape(settings.TenantId)}' is already suspended.[/]");
            return 0;
        }

        if (detail.Value.Status == "Retired")
        {
            AnsiConsole.MarkupLine($"[red]Tenant '{Markup.Escape(settings.TenantId)}' is retired and cannot be suspended.[/]");
            return 1;
        }

        if (!settings.Confirm)
        {
            var yes = AnsiConsole.Confirm(
                $"Suspend tenant [cyan]{Markup.Escape(settings.TenantId)}[/]?",
                defaultValue: false);
            if (!yes)
            {
                AnsiConsole.MarkupLine("[grey]Aborted.[/]");
                return 0;
            }
        }

        var result = await admin.SuspendTenantAsync(settings.TenantId, settings.Reason, cancellationToken);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(result.ErrorMessage ?? "Suspend failed.")}[/]");
            return 1;
        }

        AnsiConsole.MarkupLine($"[yellow]⏸ Tenant [[{Markup.Escape(settings.TenantId)}]] suspended[/]");
        AnsiConsole.WriteLine();

        var grid = new Grid();
        grid.AddColumn(new GridColumn().Width(10));
        grid.AddColumn();
        grid.AddRow("[grey]Reason[/]", Markup.Escape(settings.Reason));
        AnsiConsole.Write(grid);

        return 0;
    }
}
