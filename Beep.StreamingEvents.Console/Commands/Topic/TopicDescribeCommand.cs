using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Show detailed information about a topic")]
public sealed class TopicDescribeCommand : AsyncCommand<TopicDescribeCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<name>")]
        [Description("Topic name")]
        public string Name { get; set; } = string.Empty;
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        OperationResult<TopicDetailDto>? result = null;
        await AnsiConsole.Status()
            .StartAsync($"Loading metadata for [cyan]{settings.Name}[/]...", async ctx =>
            {
                result = await admin.GetTopicDetailAsync(settings.Name, cancellationToken);
            });

        if (result is null || !result.IsSuccess || result.Value is null)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(result?.ErrorMessage ?? $"Topic '{settings.Name}' not found.")}[/]");
            return 1;
        }

        TopicTableRenderer.RenderDescribe(result.Value);
        return 0;
    }
}
