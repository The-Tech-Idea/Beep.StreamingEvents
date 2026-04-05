using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Encryption;

/// <summary>beep-stream encryption key list</summary>
internal sealed class EncryptionKeyListCommand : AsyncCommand
{
    public override async Task<int> ExecuteAsync(CommandContext context)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.ListEncryptionKeysAsync().ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Unknown error")}");
            return 1;
        }

        var keys = result.Value!;
        if (keys.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No encryption keys found.[/]");
            return 0;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Key ID");

        foreach (var k in keys)
            table.AddRow(Markup.Escape(k));

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]Total: {keys.Count}[/]");
        return 0;
    }
}
