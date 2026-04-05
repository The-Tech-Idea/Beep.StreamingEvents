using Spectre.Console;
using Spectre.Console.Cli;
using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Storage;

[Description("Initialise (or re-initialise) storage schema — safe to run repeatedly")]
internal sealed class StorageInitCommand : AsyncCommand<StorageInitCommand.Settings>
{
    public sealed class Settings : CommandSettings { }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken ct)
    {
        var storage = PlatformHost.Services.GetRequiredService<IStreamStorageProvider>();
        var cfg     = PlatformHost.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();

        var providerName = cfg["storage.provider"] ?? "inmemory";
        AnsiConsole.MarkupLine($"Initialising [cyan]{providerName}[/] storage schema…");

        try
        {
            await storage.InitializeAsync(ct);
            AnsiConsole.MarkupLine("[green]✓ Schema initialised successfully[/]");
            return 0;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]✗ Initialisation failed: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }
}
