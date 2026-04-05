using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Tenant;

/// <summary>
/// beep-stream tenant describe &lt;tenantId&gt;
/// Shows detailed tenant metadata and quota policy.
/// </summary>
internal sealed class TenantDescribeCommand : AsyncCommand<TenantDescribeCommand.Settings>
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

        var result = await admin.GetTenantDetailAsync(settings.TenantId, cancellationToken);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(result.ErrorMessage ?? "Tenant not found.")}[/]");
            return 1;
        }

        TenantStatusRenderer.RenderDetail(result.Value!);
        return 0;
    }
}
