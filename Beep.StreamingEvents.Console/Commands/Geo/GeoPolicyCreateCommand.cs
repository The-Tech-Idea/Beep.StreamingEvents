using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Geo;

/// <summary>beep-stream geo policy create --name ... --source ... --target ... [--topics ...]</summary>
internal sealed class GeoPolicyCreateCommand : AsyncCommand<GeoPolicyCreateCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--name <name>")]
        [Description("Replication policy name.")]
        public string PolicyName { get; init; } = string.Empty;

        [CommandOption("--mode <mode>")]
        [Description("Replication mode: ActivePassive, ActiveActive, or Selective.")]
        public string Mode { get; init; } = "ActivePassive";

        [CommandOption("--source <clusterId>")]
        [Description("Source cluster ID.")]
        public string SourceClusterId { get; init; } = string.Empty;

        [CommandOption("--target|--dest <clusterId>")]
        [Description("Target cluster ID.")]
        public string TargetClusterId { get; init; } = string.Empty;

        [CommandOption("--topics <topics>")]
        [Description("Comma-separated topic names. Leave empty to replicate all topics.")]
        public string? Topics { get; init; }

        [CommandOption("--exclude-topics <topics>")]
        [Description("Comma-separated topic names to exclude.")]
        public string? ExcludeTopics { get; init; }

        [CommandOption("--conflict <strategy>")]
        [Description("Conflict strategy: LastWriterWins, OriginClusterWins, or Custom.")]
        public string ConflictStrategy { get; init; } = "LastWriterWins";
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.PolicyName)
            || string.IsNullOrWhiteSpace(settings.SourceClusterId)
            || string.IsNullOrWhiteSpace(settings.TargetClusterId))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] --name, --source, and --target are required.");
            return 1;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var vm = new CreateReplicationPolicyViewModel
        {
            PolicyName       = settings.PolicyName,
            Mode             = settings.Mode,
            ConflictStrategy = settings.ConflictStrategy,
            SourceClusterId  = settings.SourceClusterId,
            TargetClusterId  = settings.TargetClusterId,
            Topics           = ParseCsv(settings.Topics),
            ExcludeTopics    = ParseCsv(settings.ExcludeTopics)
        };

        var result = await admin.CreateReplicationPolicyAsync(vm).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Policy creation failed")}");
            return 1;
        }

        var p = result.Value!;
        AnsiConsole.MarkupLine(
            $"[green]✓ Policy '{Markup.Escape(p.PolicyName)}' created[/]  ({Markup.Escape(p.SourceClusterId)} -> {Markup.Escape(p.TargetClusterId)}, mode: {Markup.Escape(p.Mode)}, topics: {p.Topics.Count})");
        return 0;
    }

    private static List<string> ParseCsv(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }
}
