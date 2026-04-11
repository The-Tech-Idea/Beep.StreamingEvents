using Spectre.Console;
using Spectre.Console.Cli;
using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using TheTechIdea.Beep.StreamandEvents.Services;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Storage;

[Description("Copy topics and messages between two storage backends")]
internal sealed class StorageMigrateCommand : AsyncCommand<StorageMigrateCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<SOURCE_PROVIDER>")]
        [Description("Source provider: inmemory, sqlite, litedb, sqlserver, postgres, redis")]
        public string Source { get; init; } = "";

        [CommandArgument(1, "<DEST_PROVIDER>")]
        [Description("Destination provider: inmemory, sqlite, litedb, sqlserver, postgres, redis")]
        public string Dest { get; init; } = "";

        [CommandOption("--source-conn <STRING>")]
        [Description("Connection string for the source provider")]
        public string? SourceConn { get; init; }

        [CommandOption("--dest-conn <STRING>")]
        [Description("Connection string for the destination provider")]
        public string? DestConn { get; init; }

        [CommandOption("--topics <LIST>")]
        [Description("Comma-separated list of topics to migrate (default: all)")]
        public string? Topics { get; init; }

        [CommandOption("--batch-size <N>")]
        [Description("Messages per read batch (default: 500)")]
        [DefaultValue(500)]
        public int BatchSize { get; init; } = 500;

        [CommandOption("--verify")]
        [Description("Verify offsets match after migration")]
        [DefaultValue(false)]
        public bool Verify { get; init; }

        [CommandOption("--resume")]
        [Description("Resume from an existing checkpoint file")]
        [DefaultValue(false)]
        public bool Resume { get; init; }

        [CommandOption("--checkpoint <PATH>")]
        [Description("Path to the checkpoint file (default: ./beep-migrate.checkpoint.json)")]
        public string? Checkpoint { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken ct)
    {
        var activeStorage  = PlatformHost.Services.GetRequiredService<TheTechIdea.Beep.StreamandEvents.IStreamStorageProvider>();
        var facade         = PlatformHost.Services.GetRequiredService<IStorageOperationsFacade>();
        var cfg            = PlatformHost.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
        var activeProvider = BeepStreamConfigFile.NormalizeProviderName(cfg["storage.provider"]) ?? "inmemory";
        var sourceProvider = BeepStreamConfigFile.NormalizeProviderName(settings.Source) ?? settings.Source;

        TheTechIdea.Beep.StreamandEvents.IStreamStorageProvider sourceStorage;
        try
        {
            sourceStorage = !string.IsNullOrWhiteSpace(settings.SourceConn)
                || !string.Equals(sourceProvider, activeProvider, StringComparison.OrdinalIgnoreCase)
                ? ResolveProvider(sourceProvider, settings.SourceConn)
                : activeStorage;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Cannot resolve source provider: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }

        // Resolve destination provider
        TheTechIdea.Beep.StreamandEvents.IStreamStorageProvider destStorage;
        try
        {
            destStorage = ResolveProvider(settings.Dest, settings.DestConn);
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Cannot resolve destination provider: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }

        IReadOnlyList<string>? topicFilter = null;
        if (!string.IsNullOrEmpty(settings.Topics))
            topicFilter = settings.Topics.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var checkpointPath = settings.Checkpoint ?? "./beep-migrate.checkpoint.json";
        if (!settings.Resume && System.IO.File.Exists(checkpointPath))
            System.IO.File.Delete(checkpointPath);

        AnsiConsole.MarkupLine($"Migrating: [cyan]{sourceProvider}[/] → [cyan]{settings.Dest}[/]");
        if (topicFilter != null)
            AnsiConsole.MarkupLine($"  Topics  : {string.Join(", ", topicFilter)}");
        if (settings.Verify)
            AnsiConsole.MarkupLine("  Verify  : [green]yes[/]");
        AnsiConsole.WriteLine();

        var progress = new CallbackProgress<OperatorProgressUpdate>(update =>
        {
            var color = string.Equals(update.Stage, "verify", StringComparison.OrdinalIgnoreCase) ? "yellow" : "cyan";
            AnsiConsole.MarkupLine(
                $"  [{color}]{Markup.Escape(update.Stage)}[/]  {Markup.Escape(update.Message)}");
        });

        var result = await facade.MigrateAsync(
            new StorageMigrationRequest(
                sourceStorage,
                destStorage,
                topicFilter,
                settings.BatchSize,
                settings.Verify,
                checkpointPath),
            progress,
            ct).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            OperatorActionRenderer.RenderFailure(result, "Migration failed.");
            return 1;
        }

        var stats = result.Value!;
        MigrationProgressRenderer.RenderMigrationSummary(
            sourceProvider,
            settings.Dest,
            stats.TopicsCopied,
            stats.MessagesCopied,
            stats.OffsetsCopied,
            stats.Verified,
            stats.Elapsed);
        OperatorActionRenderer.RenderWarnings(result);

        return 0;
    }

    private static TheTechIdea.Beep.StreamandEvents.IStreamStorageProvider ResolveProvider(string name, string? connStr)
    {
        var cfg = new TheTechIdea.Beep.StreamandEvents.BeepStreamConfigFile();
        cfg.Set("storage.provider", name);
        if (!string.IsNullOrEmpty(connStr))
        {
            var key = name.ToLowerInvariant() switch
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

        var opts = new TheTechIdea.Beep.StreamandEvents.BeepStreamingOptions
        {
            StorageProviderName = name
        };
        TheTechIdea.Beep.StreamandEvents.BeepStreaming.ResolveProviders(opts, cfg);

        return opts.StorageProvider
            ?? throw new InvalidOperationException($"No factory registered for provider '{name}'");
    }
}
