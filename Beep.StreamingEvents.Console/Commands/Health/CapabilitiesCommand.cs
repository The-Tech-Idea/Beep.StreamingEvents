using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Health;

/// <summary>
/// beep-stream capabilities
/// Shows runtime-discoverable admin capability status by feature area.
/// </summary>
internal sealed class CapabilitiesCommand : AsyncCommand<CapabilitiesCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--format <format>")]
        [DefaultValue("table")]
        [Description("Output format: table (default) or json.")]
        public string Format { get; init; } = "table";

        [CommandOption("--enabled-only")]
        [Description("Show only capabilities that are currently enabled.")]
        public bool EnabledOnly { get; init; }

        [CommandOption("--availability <state>")]
        [Description("Filter by availability: live, optional, restricted, or all (default).")]
        public string Availability { get; init; } = "all";
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        var result = await admin.GetCapabilitiesAsync(cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        var capabilities = result.Value!
            .Where(c => !settings.EnabledOnly || c.IsEnabled)
            .Where(c => MatchesAvailability(c, settings.Availability))
            .OrderBy(c => c.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (capabilities.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No capabilities matched the current filters.[/]");
            return 0;
        }

        if (settings.Format.Equals("json", StringComparison.OrdinalIgnoreCase))
        {
            var json = JsonSerializer.Serialize(capabilities, new JsonSerializerOptions { WriteIndented = true });
            AnsiConsole.WriteLine(json);
            return 0;
        }

        AnsiConsole.Write(CapabilityTableRenderer.BuildTable(capabilities));
        return 0;
    }

    private static bool MatchesAvailability(AdminCapabilityDto capability, string filter)
    {
        if (string.IsNullOrWhiteSpace(filter) || filter.Equals("all", StringComparison.OrdinalIgnoreCase))
            return true;

        return capability.Availability.Equals(filter, StringComparison.OrdinalIgnoreCase);
    }
}