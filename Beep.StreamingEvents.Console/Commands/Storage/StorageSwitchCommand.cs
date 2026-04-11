using Spectre.Console;
using Spectre.Console.Cli;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Storage;

[Description("Switch the active storage backend (restart mode writes config; --hot migrates live data)")]
internal sealed class StorageSwitchCommand : AsyncCommand<StorageSwitchCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<PROVIDER>")]
        [Description("Target storage provider: memory, file, sqlite, litedb, sqlserver, postgres, redis")]
        public string Provider { get; init; } = "";

        [CommandOption("--connection <STRING>")]
        [Description("Connection string or data directory for the new provider")]
        public string? Connection { get; init; }

        [CommandOption("--hot")]
        [Description("Hot-switch: migrate all data to the new provider before updating config (requires restart)")]
        [DefaultValue(false)]
        public bool Hot { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken ct)
    {
        if (settings.Hot)
            AnsiConsole.MarkupLine("[yellow]Hot-switch mode:[/] migrating data to the new provider before updating config…");

        var facade = PlatformHost.Services.GetRequiredService<INodeRuntimeProfileFacade>();
        var result = await facade.SwitchStorageProviderAsync(
            new SwitchNodeStorageProviderRequest(settings.Provider, settings.Connection, settings.Hot),
            ct: ct).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            OperatorActionRenderer.RenderFailure(result, "Storage switch failed.");
            return 1;
        }

        OperatorActionRenderer.RenderWarnings(result);
        AnsiConsole.MarkupLine($"[green]✓[/] {Markup.Escape(result.Summary)}");
        return 0;
    }
}
