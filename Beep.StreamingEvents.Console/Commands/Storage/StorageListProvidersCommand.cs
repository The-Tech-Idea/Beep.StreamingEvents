using Spectre.Console;
using Spectre.Console.Cli;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Storage;

[Description("List all supported storage backend providers and their capabilities")]
internal sealed class StorageListProvidersCommand : AsyncCommand<StorageListProvidersCommand.Settings>
{
    public sealed class Settings : CommandSettings { }

    private static readonly (string Id, string Package, string MinConfig, string Notes)[] _providers =
    {
        ("inmemory",   "(built-in)",                               "none",                       "No persistence; dev/test only"),
        ("sqlite",     "Beep.StreamingEvents.Sqlite",              "--connection <file.db>",     "Single-file, zero-install"),
        ("litedb",     "Beep.StreamingEvents.LiteDB",              "--connection <file.db>",     "Document store, embedded"),
        ("sqlserver",  "Beep.StreamingEvents.SqlServer",           "--connection <conn-str>",    "SQL Server / Azure SQL"),
        ("postgres",   "Beep.StreamingEvents.PostgreSql",          "--connection <conn-str>",    "PostgreSQL ≥ 12"),
        ("redis",      "Beep.StreamingEvents.Redis",               "--connection <host:port>",   "Redis Streams; clustered"),
    };

    public override Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken ct)
    {
        var table = new Table()
            .Title("[bold]Supported Storage Providers[/]")
            .AddColumn("[bold]ID[/]")
            .AddColumn("[bold]Package[/]")
            .AddColumn("[bold]Min. Config[/]")
            .AddColumn("[bold]Notes[/]");

        foreach (var (id, pkg, min, notes) in _providers)
        {
            table.AddRow(
                $"[cyan]{id}[/]",
                $"[dim]{pkg}[/]",
                $"[grey]{min}[/]",
                notes);
        }

        AnsiConsole.Write(table);

        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[dim]Use [cyan]storage switch <provider>[/] to change the active backend.[/]");
        AnsiConsole.MarkupLine("[dim]Use [cyan]storage status[/] to see the currently active provider.[/]");

        return Task.FromResult(0);
    }
}
