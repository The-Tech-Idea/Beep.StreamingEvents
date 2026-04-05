using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Tenant;

/// <summary>
/// beep-stream tenant streams &lt;tenantId&gt;
/// Shows the stream namespace and quota for a tenant.
/// </summary>
internal sealed class TenantStreamsCommand : AsyncCommand<TenantStreamsCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<tenantId>")]
        public string TenantId { get; init; } = string.Empty;

        [CommandOption("--format <format>")]
        public string Format { get; init; } = "table";
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        var detail = await admin.GetTenantDetailAsync(settings.TenantId, cancellationToken);
        if (!detail.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(detail.ErrorMessage ?? "Tenant not found.")}[/]");
            return 1;
        }

        var dto = detail.Value!;

        if (string.Equals(settings.Format, "json", StringComparison.OrdinalIgnoreCase))
        {
            var json = System.Text.Json.JsonSerializer.Serialize(new[]
            {
                new
                {
                    tenantId   = dto.TenantId,
                    @namespace = dto.Namespace,
                    status     = dto.Status,
                    tier       = dto.Tier
                }
            }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });

            AnsiConsole.WriteLine(json);
            return 0;
        }

        AnsiConsole.MarkupLine($"[cyan]Stream Namespace: {Markup.Escape(dto.Namespace)}[/]");
        AnsiConsole.WriteLine();

        var grid = new Grid();
        grid.AddColumn(new GridColumn().Width(18));
        grid.AddColumn();

        grid.AddRow("[grey]Tenant ID[/]",     Markup.Escape(dto.TenantId));
        grid.AddRow("[grey]Status[/]",        TenantStatusRenderer.StatusBadge(dto.Status));
        grid.AddRow("[grey]Namespace[/]",     $"[italic]{Markup.Escape(dto.Namespace)}[/]");
        grid.AddRow("[grey]Naming format[/]", $"[grey]tenant.{Markup.Escape(dto.TenantId)}.<topic>[/]");

        AnsiConsole.Write(grid);

        if (dto.Quota is not null)
            TenantStatusRenderer.RenderQuota(dto.Quota);

        return 0;
    }
}
