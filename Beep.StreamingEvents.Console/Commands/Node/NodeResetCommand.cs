using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Wipe local storage and re-initialise the node")]
public sealed class NodeResetCommand : AsyncCommand<NodeResetCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--confirm")]
        [Description("Confirm that all local storage data will be permanently erased")]
        public bool Confirm { get; set; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var node = PlatformHost.Services.GetRequiredService<IBeepStreamNode>();
        var cfg  = PlatformHost.Services.GetRequiredService<BeepStreamConfigFile>();
        var provider = cfg.GetString("storage.provider", "inmemory");

        // Confirm interactively if --confirm not passed
        var confirmed = settings.Confirm;
        if (!confirmed)
        {
            confirmed = AnsiConsole.Confirm(
                $"[bold red]This will permanently wipe all data for provider '{provider}'.[/] Continue?",
                defaultValue: false);
        }

        if (!confirmed)
        {
            AnsiConsole.MarkupLine("[grey]Reset aborted.[/]");
            return 0;
        }

        // 1. Stop the node
        if (node.Status == NodeStatus.Running || node.Status == NodeStatus.Starting)
        {
            await AnsiConsole.Status()
                .StartAsync("Stopping node…", async ctx =>
                {
                    ctx.Spinner(Spinner.Known.Arc);
                    await node.StopAsync(CancellationToken.None).ConfigureAwait(false);
                }).ConfigureAwait(false);
        }

        // 2. Delete file-based artefacts if applicable
        if (provider is "sqlite" or "litedb" or "file")
        {
            var dataPath = cfg.GetString("storage.path", "./beep-data");
            if (Directory.Exists(dataPath))
            {
                await AnsiConsole.Status()
                    .StartAsync($"Deleting storage artefacts at {dataPath}…", _ =>
                    {
                        foreach (var f in Directory.GetFiles(dataPath, "*.*", SearchOption.AllDirectories))
                            File.Delete(f);
                        return Task.CompletedTask;
                    }).ConfigureAwait(false);

                AnsiConsole.MarkupLine($"[green]✓[/] Deleted storage artefacts at [grey]{Markup.Escape(dataPath)}[/]");
            }
            else
            {
                AnsiConsole.MarkupLine($"[grey]Storage path '{Markup.Escape(dataPath)}' not found — nothing to delete.[/]");
            }
        }
        else
        {
            AnsiConsole.MarkupLine($"[grey]Provider '{Markup.Escape(provider)}' is remote or in-memory — skipping local file cleanup.[/]");
        }

        // 3. Re-start (re-init re-creates schema on first use)
        await AnsiConsole.Status()
            .StartAsync("Re-initialising node…", async ctx =>
            {
                ctx.Spinner(Spinner.Known.Dots);
                await node.StartAsync(CancellationToken.None).ConfigureAwait(false);
            }).ConfigureAwait(false);

        AnsiConsole.MarkupLine($"[green]✓[/] Node [aqua]{node.NodeId}[/] reset and started fresh.");
        return 0;
    }
}
