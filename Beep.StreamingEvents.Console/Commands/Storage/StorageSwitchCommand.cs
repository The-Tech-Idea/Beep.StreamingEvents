using Spectre.Console;
using Spectre.Console.Cli;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Storage;

[Description("Switch the active storage backend (restart mode writes config; --hot migrates live data)")]
internal sealed class StorageSwitchCommand : AsyncCommand<StorageSwitchCommand.Settings>
{
    private static readonly IReadOnlySet<string> KnownProviders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "inmemory", "sqlite", "litedb", "sqlserver", "postgres", "redis"
    };

    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<PROVIDER>")]
        [Description("Target storage provider: inmemory, sqlite, litedb, sqlserver, postgres, redis")]
        public string Provider { get; init; } = "";

        [CommandOption("--connection <STRING>")]
        [Description("Connection string for the new provider")]
        public string? Connection { get; init; }

        [CommandOption("--hot")]
        [Description("Hot-switch: migrate all data to the new provider before updating config (requires restart)")]
        [DefaultValue(false)]
        public bool Hot { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken ct)
    {
        var providerName = settings.Provider.Trim().ToLowerInvariant();
        if (!KnownProviders.Contains(providerName))
        {
            AnsiConsole.MarkupLine($"[red]Unknown provider '{Markup.Escape(settings.Provider)}'.[/]  " +
                                   $"Valid: {string.Join(", ", KnownProviders)}");
            return 1;
        }

        // ── Hot switch: migrate first ────────────────────────────────────────
        if (settings.Hot)
        {
            AnsiConsole.MarkupLine("[yellow]Hot-switch mode:[/] migrating data to new provider first…");
            var source = PlatformHost.Services.GetRequiredService<TheTechIdea.Beep.StreamandEvents.IStreamStorageProvider>();
            var svc    = PlatformHost.Services.GetRequiredService<StorageMigrationService>();

            TheTechIdea.Beep.StreamandEvents.IStreamStorageProvider dest;
            try
            {
                dest = ResolveDestProvider(providerName, settings.Connection);
            }
            catch (Exception ex)
            {
                AnsiConsole.MarkupLine($"[red]Cannot resolve destination provider: {Markup.Escape(ex.Message)}[/]");
                return 1;
            }

            try
            {
                var stats = await svc.CopyAsync(source, dest, ct: ct);
                AnsiConsole.MarkupLine($"[green]✓[/] Migrated {stats.MessagesCopied:N0} messages across {stats.TopicsCopied} topics.");
            }
            catch (Exception ex)
            {
                AnsiConsole.MarkupLine($"[red]Migration failed: {Markup.Escape(ex.Message)}[/]");
                AnsiConsole.MarkupLine("Config was NOT changed. Aborting switch.");
                return 1;
            }
        }

        // ── Write new provider to ~/.beep/beep-node.json ─────────────────────
        var homeBeepDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".beep");
        Directory.CreateDirectory(homeBeepDir);
        var configPath = Path.Combine(homeBeepDir, "beep-node.json");

        Dictionary<string, object?> doc;
        if (File.Exists(configPath))
        {
            var raw = await File.ReadAllTextAsync(configPath, ct);
            doc = JsonSerializer.Deserialize<Dictionary<string, object?>>(raw)
                  ?? new Dictionary<string, object?>();
        }
        else
        {
            doc = new Dictionary<string, object?>();
        }

        doc["storageProvider"] = providerName;

        // Write connection string under the provider-specific key
        if (!string.IsNullOrEmpty(settings.Connection))
        {
            var connKey = providerName switch
            {
                "sqlite"    => "storage:sqlite:connectionString",
                "litedb"    => "storage:litedb:connectionString",
                "postgres"  => "storage:postgres:connectionString",
                "sqlserver" => "storage:sqlserver:connectionString",
                "redis"     => "storage:redis:connectionString",
                _           => null
            };
            if (connKey != null)
                doc[connKey] = settings.Connection;
        }

        var json = JsonSerializer.Serialize(doc,
            new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(configPath, json, ct);

        AnsiConsole.MarkupLine($"[green]✓[/] Storage provider switched to [cyan]{providerName}[/]");
        AnsiConsole.MarkupLine($"[grey]Saved to {Markup.Escape(configPath)}[/]");
        AnsiConsole.MarkupLine("[yellow]Restart the node for the change to take effect.[/]");
        return 0;
    }

    private static TheTechIdea.Beep.StreamandEvents.IStreamStorageProvider ResolveDestProvider(string name, string? connStr)
    {
        var cfg = new TheTechIdea.Beep.StreamandEvents.BeepStreamConfigFile();
        cfg.Set("storage.provider", name);
        if (!string.IsNullOrEmpty(connStr))
        {
            var key = name switch
            {
                "sqlite"    => "storage.sqlite.connection.string",
                "litedb"    => "storage.litedb.connection.string",
                "postgres"  => "storage.postgres.connection.string",
                "sqlserver" => "storage.sqlserver.connection.string",
                "redis"     => "storage.redis.connection.string",
                _           => "storage.connection.string"
            };
            cfg.Set(key, connStr);
        }

        var opts = new TheTechIdea.Beep.StreamandEvents.BeepStreamingOptions { StorageProviderName = name };
        TheTechIdea.Beep.StreamandEvents.BeepStreaming.ResolveProviders(opts, cfg);

        return opts.StorageProvider
            ?? throw new InvalidOperationException($"No factory registered for provider '{name}'");
    }
}
