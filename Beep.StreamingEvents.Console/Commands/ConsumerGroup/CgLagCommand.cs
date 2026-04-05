using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.ConsumerGroup;

/// <summary>
/// beep-stream cg lag &lt;group&gt; [--topic name] [--format table|json|csv]
/// Single-shot lag snapshot.
/// </summary>
internal sealed class CgLagCommand : AsyncCommand<CgLagCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<group>")]
        [Description("Consumer group ID.")]
        public string Group { get; init; } = string.Empty;

        [CommandOption("--topic <name>")]
        [Description("Filter to a specific topic (default: all topics).")]
        public string? Topic { get; init; }

        [CommandOption("--format <format>")]
        [Description("Output format: table (default) | json | csv")]
        public string Format { get; init; } = "table";
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.Group))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] <group> is required.");
            return 1;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.GetConsumerGroupDetailAsync(settings.Group, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Group not found")}");
            return 1;
        }

        var detail = result.Value!;
        IReadOnlyList<PartitionLagDto> lags = detail.PartitionLags;

        // Filter by topic if requested
        if (!string.IsNullOrWhiteSpace(settings.Topic))
            lags = lags.Where(l => l.Topic.Equals(settings.Topic, StringComparison.OrdinalIgnoreCase)).ToList();

        if (lags.Count == 0)
        {
            AnsiConsole.MarkupLine($"[grey]No lag data found for group [bold]{Markup.Escape(settings.Group)}[/].[/]");
            return 0;
        }

        switch (settings.Format.ToLowerInvariant())
        {
            case "json":
                var json = JsonSerializer.Serialize(lags.Select(p => new
                {
                    topic         = p.Topic,
                    partition     = p.Partition,
                    endOffset     = p.EndOffset,
                    currentOffset = p.CurrentOffset,
                    lag           = p.Lag
                }), new JsonSerializerOptions { WriteIndented = true });
                System.Console.WriteLine(json);
                break;

            case "csv":
                System.Console.WriteLine("topic,partition,endOffset,currentOffset,lag");
                foreach (var p in lags)
                    System.Console.WriteLine($"{p.Topic},{p.Partition},{p.EndOffset},{p.CurrentOffset},{p.Lag}");
                break;

            default: // table
                AnsiConsole.Write(LagDashboardRenderer.BuildPartitionTable(settings.Group, lags));
                break;
        }

        return 0;
    }
}
