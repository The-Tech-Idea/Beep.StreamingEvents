using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;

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
        var facade = PlatformHost.Services.GetRequiredService<ITenantLifecycleFacade>();

        var result = await facade.ActivateAsync(settings.TenantId, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            OperatorActionRenderer.RenderFailure(result, "Activation failed.");
            return 1;
        }

        if (result.IsNoOp)
        {
            AnsiConsole.MarkupLine($"[yellow]{Markup.Escape(result.Summary)}[/]");
            return 0;
        }

        AnsiConsole.MarkupLine($"[green]● Tenant [[{Markup.Escape(settings.TenantId)}]] activated[/]");
        OperatorActionRenderer.RenderWarnings(result);
        return 0;
    }
}
