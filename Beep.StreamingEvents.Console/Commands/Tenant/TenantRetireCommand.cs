using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;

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
        var facade = PlatformHost.Services.GetRequiredService<ITenantLifecycleFacade>();

        if (!settings.Confirm)
        {
            AnsiConsole.MarkupLine("[red]--confirm is required to retire a tenant.[/]");
            AnsiConsole.MarkupLine("[grey]This operation is irreversible.[/]");
            return 1;
        }

        TenantRetireProgressRenderer.RenderPlan(settings.TenantId);

        var progress = new CallbackProgress<OperatorProgressUpdate>(update =>
        {
            var stepIndex = update.StepIndex.GetValueOrDefault();
            TenantRetireProgressRenderer.RenderStep(Math.Max(stepIndex - 1, 0), update.Note);
        });

        var result = await facade.RetireAsync(
            new TenantRetirementRequest(settings.TenantId),
            progress,
            cancellationToken).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            OperatorActionRenderer.RenderFailure(result, "Retire failed.");
            return 1;
        }

        if (result.IsNoOp)
        {
            AnsiConsole.MarkupLine($"[yellow]{Markup.Escape(result.Summary)}[/]");
            return 0;
        }

        TenantRetireProgressRenderer.RenderSuccess(settings.TenantId);
        OperatorActionRenderer.RenderWarnings(result);
        return 0;
    }
}
