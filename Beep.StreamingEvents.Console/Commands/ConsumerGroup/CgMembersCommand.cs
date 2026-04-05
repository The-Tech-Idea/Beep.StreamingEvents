using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.ConsumerGroup;

/// <summary>
/// beep-stream cg members &lt;group&gt;
/// Shows the currently active members and their partition assignments.
/// </summary>
internal sealed class CgMembersCommand : AsyncCommand<CgMembersCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<group>")]
        [Description("Consumer group ID.")]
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

        // Group header
        AnsiConsole.MarkupLine(
            $"[bold]{Markup.Escape(detail.GroupId)}[/]  " +
            $"State: [yellow]{detail.State}[/]  " +
            $"Members: [bold]{detail.MemberCount}[/]");

        if (detail.Members.Count == 0)
        {
            AnsiConsole.MarkupLine(
                $"[grey]No active members found for group [bold]{Markup.Escape(settings.Group)}[/].[/]");
            return 0;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title($"[bold]Active members of [[{Markup.Escape(settings.Group)}]][/]")
            .AddColumn(new TableColumn("[bold]Member ID[/]").LeftAligned())
            .AddColumn(new TableColumn("[bold]Client ID[/]").Centered())
            .AddColumn(new TableColumn("[bold]Host[/]").Centered())
            .AddColumn(new TableColumn("[bold]Assigned Topics[/]").LeftAligned());

        foreach (var m in detail.Members)
        {
            table.AddRow(
                Markup.Escape(m.MemberId),
                Markup.Escape(m.ClientId),
                Markup.Escape(m.Host),
                m.AssignedTopics.Count == 0 ? "—" : Markup.Escape(string.Join(", ", m.AssignedTopics)));
        }

        AnsiConsole.Write(table);
        return 0;
    }
}
