using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;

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
        var facade = PlatformHost.Services.GetRequiredService<ITenantLifecycleFacade>();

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

        var result = await facade.SuspendAsync(
            new TenantSuspensionRequest(settings.TenantId, settings.Reason),
            cancellationToken).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            OperatorActionRenderer.RenderFailure(result, "Suspend failed.");
            return 1;
        }

        if (result.IsNoOp)
        {
            AnsiConsole.MarkupLine($"[yellow]{Markup.Escape(result.Summary)}[/]");
            return 0;
        }

        AnsiConsole.MarkupLine($"[yellow]⏸ Tenant [[{Markup.Escape(settings.TenantId)}]] suspended[/]");
        AnsiConsole.WriteLine();

        var grid = new Grid();
        grid.AddColumn(new GridColumn().Width(10));
        grid.AddColumn();
        grid.AddRow("[grey]Reason[/]", Markup.Escape(settings.Reason));
        AnsiConsole.Write(grid);
        OperatorActionRenderer.RenderWarnings(result);

        return 0;
    }
}
