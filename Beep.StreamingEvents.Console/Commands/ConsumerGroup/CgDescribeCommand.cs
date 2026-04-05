using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.ConsumerGroup;

/// <summary>
/// beep-stream cg describe &lt;group&gt;
/// Shows per-partition lag table plus member assignments.
/// </summary>
internal sealed class CgDescribeCommand : AsyncCommand<CgDescribeCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<group>")]
        [Description("Consumer group ID to describe.")]
        public string Group { get; init; } = string.Empty;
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

        // Header
        AnsiConsole.MarkupLine(
            $"Group: [bold]{Markup.Escape(detail.GroupId)}[/]   " +
            $"State: [yellow]{detail.State}[/]   " +
            $"Members: [bold]{detail.MemberCount}[/]");

        // Partition lag table
        if (detail.PartitionLags.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No committed offsets found for this group.[/]");
        }
        else
        {
            AnsiConsole.Write(LagDashboardRenderer.BuildPartitionTable(detail.GroupId, detail.PartitionLags));
        }

        // Members
        if (detail.Members.Count > 0)
        {
            var mt = new Table()
                .Border(TableBorder.Rounded)
                .Title("[bold]Members[/]")
                .AddColumn("[bold]Member ID[/]")
                .AddColumn("[bold]Client ID[/]")
                .AddColumn("[bold]Host[/]")
                .AddColumn("[bold]Assigned Topics[/]");

            foreach (var m in detail.Members)
            {
                mt.AddRow(
                    Markup.Escape(m.MemberId),
                    Markup.Escape(m.ClientId),
                    Markup.Escape(m.Host),
                    m.AssignedTopics.Count == 0 ? "—" : Markup.Escape(string.Join(", ", m.AssignedTopics)));
            }

            AnsiConsole.Write(mt);
        }

        return 0;
    }
}
