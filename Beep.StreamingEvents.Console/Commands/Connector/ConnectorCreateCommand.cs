using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Connector;

/// <summary>
/// beep-stream connector create &lt;name&gt; --class ... --topic ... [--tasks n] [--props "k=v,..."]
/// Deploys a new connector.
/// </summary>
internal sealed class ConnectorCreateCommand : AsyncCommand<ConnectorCreateCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<name>")]
        [Description("Connector name.")]
        public string Name { get; init; } = string.Empty;

        [CommandOption("--class <className>")]
        [Description("Connector class to deploy.")]
        public string ConnectorClass { get; init; } = string.Empty;

        [CommandOption("--topic <topic>")]
        [Description("Target topic for the connector.")]
        public string Topic { get; init; } = string.Empty;

        [CommandOption("--tasks <n>")]
        [Description("Number of connector tasks (default: 1).")]
        public int Tasks { get; init; } = 1;

        [CommandOption("--props <props>")]
        [Description("Comma-separated key=value properties.")]
        public string? Props { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.ConnectorClass))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] --class is required.");
            return 1;
        }
        if (string.IsNullOrWhiteSpace(settings.Topic))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] --topic is required.");
            return 1;
        }

        var props = new Dictionary<string, string>();
        if (!string.IsNullOrWhiteSpace(settings.Props))
        {
            foreach (var pair in settings.Props.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var idx = pair.IndexOf('=');
                if (idx > 0)
                    props[pair[..idx].Trim()] = pair[(idx + 1)..].Trim();
            }
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var vm = new CreateConnectorViewModel
        {
            ConnectorName  = settings.Name,
            ConnectorClass = settings.ConnectorClass,
            Topic          = settings.Topic,
            TasksMax       = settings.Tasks,
            Properties     = props
        };

        var result = await admin.CreateConnectorAsync(vm).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Creation failed")}");
            return 1;
        }

        var c = result.Value!;
        AnsiConsole.MarkupLine($"[green]✓ Connector '{Markup.Escape(c.Name)}' created[/]  ({Markup.Escape(c.Type)} · {Markup.Escape(c.Direction)} · {Markup.Escape(c.Topic)} · {c.TaskCount} tasks)");
        return 0;
    }
}
