using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Tenant;

/// <summary>
/// beep-stream tenant activate &lt;tenantId&gt;
/// Re-activates a suspended tenant.
/// </summary>
internal sealed class TenantActivateCommand : AsyncCommand<TenantActivateCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<tenantId>")]
        public string TenantId { get; init; } = string.Empty;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        // Pre-check current state
        var detail = await admin.GetTenantDetailAsync(settings.TenantId, cancellationToken);
        if (!detail.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(detail.ErrorMessage ?? "Tenant not found.")}[/]");
            return 1;
        }

        if (detail.Value!.Status == "Active")
        {
            AnsiConsole.MarkupLine($"[yellow]Tenant '{Markup.Escape(settings.TenantId)}' is already active.[/]");
            return 0;
        }

        if (detail.Value.Status == "Retired")
        {
            AnsiConsole.MarkupLine($"[red]Tenant '{Markup.Escape(settings.TenantId)}' is retired and cannot be re-activated.[/]");
            return 1;
        }

        var result = await admin.ActivateTenantAsync(settings.TenantId, cancellationToken);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(result.ErrorMessage ?? "Activation failed.")}[/]");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]● Tenant [[{Markup.Escape(settings.TenantId)}]] activated[/]");
        return 0;
    }
}
