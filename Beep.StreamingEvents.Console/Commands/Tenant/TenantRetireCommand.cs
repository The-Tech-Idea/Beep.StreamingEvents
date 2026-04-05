using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Tenant;

/// <summary>
/// beep-stream tenant retire &lt;tenantId&gt; --confirm
/// Permanently decommissions a tenant via a 5-step workflow.
/// </summary>
internal sealed class TenantRetireCommand : AsyncCommand<TenantRetireCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<tenantId>")]
        public string TenantId { get; init; } = string.Empty;

        [CommandOption("--confirm")]
        public bool Confirm { get; init; }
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

        if (detail.Value!.Status == "Retired")
        {
            AnsiConsole.MarkupLine($"[yellow]Tenant '{Markup.Escape(settings.TenantId)}' is already retired.[/]");
            return 0;
        }

        if (!settings.Confirm)
        {
            AnsiConsole.MarkupLine("[red]--confirm is required to retire a tenant.[/]");
            AnsiConsole.MarkupLine("[grey]This operation is irreversible.[/]");
            return 1;
        }

        TenantRetireProgressRenderer.RenderPlan(settings.TenantId);

        var result = await admin.RetireTenantAsync(
            settings.TenantId,
            stepCallback: (step, note) => TenantRetireProgressRenderer.RenderStep(step, note),
            ct: cancellationToken);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(result.ErrorMessage ?? "Retire failed.")}[/]");
            return 1;
        }

        TenantRetireProgressRenderer.RenderSuccess(settings.TenantId);
        return 0;
    }
}
