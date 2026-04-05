using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Geo;

/// <summary>beep-stream geo cluster register --id ... --endpoint ... --region ... [--role ...] [--token ...]</summary>
internal sealed class GeoClusterRegisterCommand : AsyncCommand<GeoClusterRegisterCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--id <clusterId>")]
        [Description("Unique cluster identifier.")]
        public string ClusterId { get; init; } = string.Empty;

        [CommandOption("--endpoint <url>")]
        [Description("Remote cluster endpoint URL.")]
        public string Endpoint { get; init; } = string.Empty;

        [CommandOption("--region <name>")]
        [Description("Region name (e.g. us-east, eu-west).")]
        public string Region { get; init; } = string.Empty;

        [CommandOption("--role <role>")]
        [Description("Cluster role: Primary, Mirror, Peer (default: Primary).")]
        public string Role { get; init; } = "Primary";

        [CommandOption("--token <auth>")]
        [Description("Authentication token for the remote cluster.")]
        public string? Token { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.ClusterId) || string.IsNullOrWhiteSpace(settings.Endpoint))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] --id and --endpoint are required.");
            return 1;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var vm = new RegisterClusterViewModel
        {
            ClusterId = settings.ClusterId,
            Endpoint  = settings.Endpoint,
            Region    = settings.Region,
            Role      = settings.Role,
            AuthToken = settings.Token ?? string.Empty
        };

        var result = await admin.RegisterClusterAsync(vm).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Registration failed")}");
            return 1;
        }

        var c = result.Value!;
        AnsiConsole.MarkupLine($"[green]✓ Remote cluster '{Markup.Escape(c.ClusterId)}' registered[/]  (region: {Markup.Escape(c.Region)}, role: {Markup.Escape(c.Role)})");
        return 0;
    }
}
