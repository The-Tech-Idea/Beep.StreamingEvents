using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Geo;

/// <summary>beep-stream geo policy list</summary>
internal sealed class GeoPolicyListCommand : AsyncCommand
{
    public override async Task<int> ExecuteAsync(CommandContext context)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.ListReplicationPoliciesAsync().ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        GeoClusterTableRenderer.RenderPolicies(result.Value!);
        return 0;
    }
}
