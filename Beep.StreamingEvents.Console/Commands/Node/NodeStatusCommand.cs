using System.ComponentModel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;

namespace TheTechIdea.Beep.StreamandEvents.Console;

/// <summary>
/// <c>beep-stream node status [--format json|table]</c> — prints a summary table or JSON of the running node.
/// </summary>
[Description("Show node status")]
public sealed class NodeStatusCommand : AsyncCommand<NodeStatusCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--format <FORMAT>")]
        [Description("Output format: table (default), json")]
        [DefaultValue("table")]
        public string Format { get; set; } = "table";
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var node     = PlatformHost.Services.GetRequiredService<IBeepStreamNode>();
        var cfg      = PlatformHost.Services.GetRequiredService<BeepStreamConfigFile>();
        var hostConfiguration = PlatformHost.Services.GetRequiredService<IConfiguration>();
        var provider = cfg.GetString("storage.provider", "inmemory");
        var diagnostics = ConsoleConfigDiagnostics.Describe(hostConfiguration, cfg.Properties);

        foreach (var warning in diagnostics.Warnings)
            AnsiConsole.MarkupLine($"[yellow]{Markup.Escape(warning)}[/]");

        if (settings.Format.Equals("json", StringComparison.OrdinalIgnoreCase))
        {
            var health = node.GetHealth();
            var json = System.Text.Json.JsonSerializer.Serialize(new
            {
                nodeId           = node.NodeId,
                status           = node.Status.ToString(),
                role             = node.Role.ToString(),
                storageProvider  = provider,
                uptimeSeconds    = (long)health.Uptime.TotalSeconds,
                topicCount       = health.TopicCount,
                assignedPartitions = node.AssignedPartitions
                    .ToDictionary(kv => kv.Key, kv => kv.Value.ToList()),
                machine          = Environment.MachineName,
                pid              = Environment.ProcessId,
                configDiagnostics = diagnostics.Warnings
            }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });

            System.Console.WriteLine(json);
        }
        else
        {
            AnsiConsole.Write(NodeStatusRenderer.BuildStatusTable(node, provider, diagnostics.ToDisplayMap()));
            if (diagnostics.Layers.Count > 0)
                AnsiConsole.Write(NodeStatusRenderer.BuildConfigSourceTable(diagnostics.Layers));
            AnsiConsole.Write(NodeStatusRenderer.BuildProcessTable());
        }

        await Task.CompletedTask;
        return 0;
    }
}
