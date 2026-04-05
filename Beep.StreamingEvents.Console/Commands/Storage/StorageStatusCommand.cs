using Spectre.Console;
using Spectre.Console.Cli;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Storage;

[Description("Show current storage backend status, provider info and ping latency")]
internal sealed class StorageStatusCommand : AsyncCommand<StorageStatusCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--format")]
        [Description("Output format: table (default) or json")]
        [DefaultValue("table")]
        public string Format { get; init; } = "table";
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken ct)
    {
        var storage = PlatformHost.Services.GetRequiredService<IStreamStorageProvider>();
        var cfg     = PlatformHost.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();

        var providerName = cfg["storage.provider"] ?? "inmemory";

        // Build connection info string (mask passwords)
        string connInfo = providerName switch
        {
            "sqlite"    => cfg["storage.sqlite.connection.string"]    ?? "(default)",
            "litedb"    => cfg["storage.litedb.connection.string"]    ?? "(default)",
            "postgres"  => MaskPassword(cfg["storage.postgres.connection.string"]   ?? "(default)"),
            "sqlserver" => MaskPassword(cfg["storage.sqlserver.connection.string"]  ?? "(default)"),
            "redis"     => MaskPassword(cfg["storage.redis.connection.string"]      ?? "(default)"),
            _           => "(in-process)"
        };

        // Ping — measure ListTopicsAsync latency
        var sw = Stopwatch.StartNew();
        int topicCount = 0;
        string pingStatus = "OK";
        string errorMsg   = "";
        try
        {
            var topics = await storage.ListTopicsAsync(ct);
            topicCount = topics.Count;
        }
        catch (Exception ex)
        {
            pingStatus = "ERROR";
            errorMsg   = ex.Message;
        }
        sw.Stop();

        if (settings.Format == "json")
        {
            var obj = new
            {
                provider   = providerName,
                connection = connInfo,
                topicCount,
                pingMs     = sw.ElapsedMilliseconds,
                status     = pingStatus,
                error      = errorMsg
            };
            AnsiConsole.WriteLine(System.Text.Json.JsonSerializer.Serialize(obj,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        else
        {
            var table = new Table()
                .AddColumn("Property")
                .AddColumn("Value");

            table.AddRow("Provider",    $"[cyan]{providerName}[/]");
            table.AddRow("Connection",  Markup.Escape(connInfo));
            table.AddRow("Topics",      topicCount.ToString());
            table.AddRow("Ping",        $"{sw.ElapsedMilliseconds} ms");

            if (pingStatus == "OK")
                table.AddRow("Status", "[green]● Connected[/]");
            else
                table.AddRow("Status", $"[red]✗ {Markup.Escape(errorMsg)}[/]");

            AnsiConsole.Write(table);
        }

        return 0;
    }

    private static string MaskPassword(string connStr)
    {
        // Replace password= ... ; patterns
        return System.Text.RegularExpressions.Regex.Replace(
            connStr,
            @"(?i)(password|pwd)\s*=\s*[^;]+",
            "$1=***");
    }
}
