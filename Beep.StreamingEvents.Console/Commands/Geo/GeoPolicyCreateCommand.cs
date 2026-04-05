using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Geo;

/// <summary>beep-stream geo policy create --name ... --mode ... --source ... --dest ...</summary>
internal sealed class GeoPolicyCreateCommand : AsyncCommand<GeoPolicyCreateCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--name <name>")]
        [Description("Replication policy name.")]
        public string PolicyName { get; init; } = string.Empty;

        [CommandOption("--mode <mode>")]
        [Description("Replication mode: async, sync, semi-sync (default: async).")]
        public string Mode { get; init; } = "async";

        [CommandOption("--source <topics>")]
        [Description("Comma-separated source topic names.")]
        public string Source { get; init; } = string.Empty;

        [CommandOption("--dest <clusters>")]
        [Description("Comma-separated destination cluster IDs.")]
        public string Dest { get; init; } = string.Empty;

        [CommandOption("--filter <expr>")]
        [Description("Optional filter expression for replication.")]
        public string? Filter { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.PolicyName) || string.IsNullOrWhiteSpace(settings.Source))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] --name and --source are required.");
            return 1;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var vm = new CreateReplicationPolicyViewModel
        {
            PolicyName         = settings.PolicyName,
            Mode               = settings.Mode,
            SourceTopics       = settings.Source.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
            DestinationClusters = settings.Dest.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
            FilterExpression   = settings.Filter
        };

        var result = await admin.CreateReplicationPolicyAsync(vm).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Policy creation failed")}");
            return 1;
        }

        var p = result.Value!;
        AnsiConsole.MarkupLine($"[green]✓ Policy '{Markup.Escape(p.PolicyName)}' created[/]  (mode: {Markup.Escape(p.Mode)}, topics: {p.SourceTopics.Count})");
        return 0;
    }
}
