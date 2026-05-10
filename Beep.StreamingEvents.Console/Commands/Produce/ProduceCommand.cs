using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Produce messages to a topic")]
public sealed class ProduceCommand : AsyncCommand<ProduceCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<topic>")]
        [Description("Target topic")]
        public string Topic { get; set; } = string.Empty;

        [CommandArgument(1, "[message]")]
        [Description("UTF-8 message payload")]
        public string? Message { get; set; }

        [CommandOption("--file")]
        [Description("Read payload from a file (single message)")]
        public string? FilePath { get; set; }

        [CommandOption("--stdin")]
        [Description("Read NDJSON payloads from stdin, one per line")]
        public bool Stdin { get; set; }

        [CommandOption("-n|--count")]
        [Description("Number of messages to generate (default: 1)")]
        public int Count { get; set; } = 1;

        [CommandOption("--rate")]
        [Description("Target rate msgs/sec for load generation (default: 100)")]
        public int Rate { get; set; } = 100;

        [CommandOption("-p|--partition")]
        [Description("Target partition index; -1 = auto-select (default)")]
        public int Partition { get; set; } = -1;

        [CommandOption("-k|--key")]
        [Description("Partition key string")]
        public string? Key { get; set; }

        [CommandOption("--headers")]
        [Description("Headers as comma-separated key=value pairs")]
        public string? Headers { get; set; }

        [CommandOption("--event-type")]
        [Description("EventType field value")]
        public string? EventType { get; set; }

        [CommandOption("--content-type")]
        [Description("Content-Type header value")]
        public string? ContentType { get; set; }

        [CommandOption("--idempotent")]
        [Description("Derive EventId from SHA-256 of payload (idempotent produce)")]
        public bool Idempotent { get; set; }

        [CommandOption("--correlation-id")]
        [Description("Set correlation-id header")]
        public string? CorrelationId { get; set; }

        [CommandOption("-q|--quiet")]
        [Description("Suppress per-message confirmation output")]
        public bool Quiet { get; set; }
    }

    // ─────────────────────────────────────────────────────────────────────────

    public override async Task<int> ExecuteAsync(
        CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var storage = PlatformHost.Services.GetRequiredService<IStreamStorageProvider>();

        if (!await storage.TopicExistsAsync(settings.Topic, cancellationToken).ConfigureAwait(false))
        {
            AnsiConsole.MarkupLine($"[red]Topic '{Markup.Escape(settings.Topic)}' not found.[/]");
            return 1;
        }

        var meta = await storage.GetTopicMetadataAsync(settings.Topic, cancellationToken).ConfigureAwait(false);

        // ── Load-generator mode ───────────────────────────────────────────────
        if (settings.Count > 1 && !settings.Stdin && settings.FilePath is null)
        {
            var svc    = new LoadGeneratorService();
            var errors = await ProduceProgressRenderer.RunAsync(
                svc, storage,
                settings.Topic, settings.Partition, meta.PartitionCount,
                settings.Count, settings.Rate, null, cancellationToken).ConfigureAwait(false);

            AnsiConsole.MarkupLine(
                $"\n[green]✓[/] Produced {settings.Count - errors}/{settings.Count}. " +
                (errors > 0 ? $"[red]{errors} error(s)[/]." : "[grey]No errors.[/]"));
            return errors > 0 ? 1 : 0;
        }

        // ── Stdin NDJSON mode ─────────────────────────────────────────────────
        if (settings.Stdin)
            return await ProduceFromStdinAsync(storage, meta, settings, cancellationToken).ConfigureAwait(false);

        // ── File mode ─────────────────────────────────────────────────────────
        if (settings.FilePath is not null)
            return await ProduceFromFileAsync(storage, meta, settings, cancellationToken).ConfigureAwait(false);

        // ── Single message mode ───────────────────────────────────────────────
        if (settings.Message is null)
        {
            AnsiConsole.MarkupLine(
                "[red]Provide a message, --file, --stdin, or --count for load generation.[/]");
            return 1;
        }

        return await ProduceSingleAsync(
            storage, meta, settings,
            System.Text.Encoding.UTF8.GetBytes(settings.Message),
            cancellationToken).ConfigureAwait(false);
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    private static async Task<int> ProduceFromStdinAsync(
        IStreamStorageProvider storage, StoredTopicMetadata meta,
        Settings settings, CancellationToken ct)
    {
        int total = 0, errors = 0;
        string? line;
        while ((line = await System.Console.In.ReadLineAsync(ct).ConfigureAwait(false)) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                await ProduceSingleAsync(
                    storage, meta, settings,
                    System.Text.Encoding.UTF8.GetBytes(line), ct).ConfigureAwait(false);
                total++;
            }
            catch { errors++; }
        }
        if (!settings.Quiet)
            AnsiConsole.MarkupLine($"[green]✓[/] Produced {total} message(s). Errors: {errors}");
        return errors > 0 ? 1 : 0;
    }

    private static async Task<int> ProduceFromFileAsync(
        IStreamStorageProvider storage, StoredTopicMetadata meta,
        Settings settings, CancellationToken ct)
    {
        var bytes = await File.ReadAllBytesAsync(settings.FilePath!, ct).ConfigureAwait(false);
        return await ProduceSingleAsync(storage, meta, settings, bytes, ct).ConfigureAwait(false);
    }

    private static async Task<int> ProduceSingleAsync(
        IStreamStorageProvider storage, StoredTopicMetadata meta,
        Settings settings, byte[] payload, CancellationToken ct)
    {
        var headers = ParseHeaders(settings.Headers);
        if (!string.IsNullOrEmpty(settings.ContentType))
            headers["content-type"] = settings.ContentType;
        if (!string.IsNullOrEmpty(settings.CorrelationId))
            headers["correlation-id"] = settings.CorrelationId;

        var eventId = settings.Idempotent
            ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload))[..16]
            : Guid.NewGuid().ToString();

        var msg = new StoredMessage
        {
            Key       = settings.Key ?? string.Empty,
            Value     = payload,
            Headers   = headers,
            EventType = settings.EventType ?? string.Empty,
            EventId   = eventId,
            Timestamp = DateTime.UtcNow
        };

        var partition = SelectPartition(settings.Partition, settings.Key, meta.PartitionCount);
        var offset    = await storage.AppendAsync(settings.Topic, partition, msg, ct).ConfigureAwait(false);

        if (!settings.Quiet)
        {
            AnsiConsole.MarkupLine(
                $"[green]✓[/]  Message produced to [[{Markup.Escape(settings.Topic)}]] " +
                $"partition {partition} at offset {offset}");
            AnsiConsole.MarkupLine($"   Event ID  : [grey]{eventId}[/]");
            AnsiConsole.MarkupLine($"   Timestamp : [grey]{msg.Timestamp:yyyy-MM-dd HH:mm:ss} UTC[/]");
        }
        return 0;
    }

    // ── Utilities ─────────────────────────────────────────────────────────────

    private static int SelectPartition(int specified, string? key, int partitionCount)
    {
        if (partitionCount <= 0) return 0;
        if (specified >= 0) return specified % partitionCount;
        if (!string.IsNullOrEmpty(key))
            return Math.Abs(key.GetHashCode()) % partitionCount;
        return 0;
    }

    private static Dictionary<string, string> ParseHeaders(string? raw)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw)) return dict;
        foreach (var pair in raw.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            if (idx > 0) dict[pair[..idx].Trim()] = pair[(idx + 1)..].Trim();
        }
        return dict;
    }
}
