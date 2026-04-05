using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Show node status")]
public sealed class NodeStatusCommandV2 : AsyncCommand<NodeStatusCommandV2.Settings>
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
        var provider = cfg.GetString("storage.provider", "inmemory");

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
                pid              = Environment.ProcessId
            }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });

            System.Console.WriteLine(json);
        }
        else
        {
            AnsiConsole.Write(NodeStatusRenderer.BuildStatusTable(node, provider));
            AnsiConsole.Write(NodeStatusRenderer.BuildProcessTable());
        }

        await Task.CompletedTask;
        return 0;
    }
}
