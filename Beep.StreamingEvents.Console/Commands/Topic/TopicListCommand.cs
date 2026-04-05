using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("List all topics")]
public sealed class TopicListCommand : AsyncCommand<TopicListCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--format")]
        [Description("Output format: table (default) or json")]
        public string Format { get; set; } = "table";

        [CommandOption("--page")]
        [Description("Page number (default: 1)")]
        public int Page { get; set; } = 1;

        [CommandOption("--page-size")]
        [Description("Items per page (default: 100)")]
        public int PageSize { get; set; } = 100;

        [CommandOption("--search")]
        [Description("Filter topics by name")]
        public string? Search { get; set; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        PagedResult<TopicSummaryDto>? topics = null;

        await AnsiConsole.Status()
            .StartAsync("Fetching topics...", async ctx =>
            {
                var result = await admin.GetTopicsAsync(
                    new PaginationRequest { Page = settings.Page, PageSize = settings.PageSize },
                    settings.Search,
                    cancellationToken);

                if (!result.IsSuccess)
                {
                    AnsiConsole.MarkupLine($"[red]Error: {Markup.Escape(result.ErrorMessage ?? "Unknown error")}[/]");
                    return;
                }
                topics = result.Value;
            });

        if (topics is null || topics.Items.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No topics found.[/]");
            return 0;
        }

        if (settings.Format.Equals("json", StringComparison.OrdinalIgnoreCase))
        {
            AnsiConsole.WriteLine(System.Text.Json.JsonSerializer.Serialize(topics.Items,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        else
        {
            AnsiConsole.Write(TopicTableRenderer.BuildTopicListTable(topics.Items.ToList()));
            if (topics.TotalPages > 1)
                AnsiConsole.MarkupLine($"[grey]Page {topics.Page}/{topics.TotalPages} — {topics.TotalCount} total[/]");
        }

        return 0;
    }
}
