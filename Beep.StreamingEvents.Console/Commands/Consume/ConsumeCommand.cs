using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Consume messages from a topic (live tail)")]
public sealed class ConsumeCommand : AsyncCommand<ConsumeCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<topic>")]
        [Description("Source topic")]
        public string Topic { get; set; } = string.Empty;

        [CommandOption("-g|--group")]
        [Description("Consumer group name (enables offset tracking)")]
        public string? Group { get; set; }

        [CommandOption("--from-beginning")]
        [Description("Start from the earliest available offset")]
        public bool FromBeginning { get; set; }

        [CommandOption("--from-offset")]
        [Description("Start from a specific offset")]
        public long? FromOffset { get; set; }

        [CommandOption("-p|--partition")]
        [Description("Consume from one partition only; -1 = all (default)")]
        public int Partition { get; set; } = -1;

        [CommandOption("--max")]
        [Description("Stop after N messages; -1 = unlimited (default)")]
        public int Max { get; set; } = -1;

        [CommandOption("--format")]
        [Description("Output format: table (default), raw, json, hex")]
        public string Format { get; set; } = "table";

        [CommandOption("--filter")]
        [Description("Header filter key=value; repeat for multiple (AND logic)")]
        public string[]? Filters { get; set; }

        [CommandOption("--timeout")]
        [Description("Stop after a duration, e.g. 10s, 5m, 1h")]
        public string? Timeout { get; set; }

        [CommandOption("--commit")]
        [Description("Commit offsets after consuming (requires --group)")]
        public bool Commit { get; set; }

        [CommandOption("--no-color")]
        [Description("Plain output, suitable for pipes")]
        public bool NoColor { get; set; }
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

        // Cancellation: user Ctrl-C plus optional --timeout
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (ParseDuration(settings.Timeout) is { } timeout) cts.CancelAfter(timeout);
        var ct = cts.Token;

        // Partition list
        var partitions = settings.Partition >= 0
            ? new[] { settings.Partition }
            : Enumerable.Range(0, Math.Max(1, meta.PartitionCount)).ToArray();

        // Resolve starting offsets per partition
        var offsets = new Dictionary<int, long>();
        foreach (var p in partitions)
        {
            offsets[p] = await ResolveStartOffsetAsync(storage, settings, p, cancellationToken).ConfigureAwait(false);
        }

        // Header line
        if (!settings.NoColor)
            AnsiConsole.MarkupLine(
                $"Consuming [cyan]{Markup.Escape(settings.Topic)}[/] — " +
                (settings.Partition >= 0 ? $"partition {settings.Partition}" : "all partitions") +
                " — [grey]Ctrl-C to stop[/]");

        // Dispatch to table vs line renderer
        int total;
        var fmt = settings.Format.Trim().ToLowerInvariant();

        if (fmt == "table" && !settings.NoColor)
        {
            var liveTable = MessageRenderer.CreateMessageTable();
            total = 0;

            await AnsiConsole.Live(liveTable)
                .StartAsync(async ctx =>
                {
                    total = await RunConsumeLoopAsync(storage, settings, partitions, offsets,
                        (msg, p) =>
                        {
                            liveTable.AddRow(MessageRenderer.BuildTableRow(msg, p)); // string[]
                            ctx.Refresh();
                        }, ct).ConfigureAwait(false);
                }).ConfigureAwait(false);
        }
        else
        {
            Action<StoredMessage, int> render = fmt switch
            {
                "json" => MessageRenderer.RenderJson,
                "hex"  => MessageRenderer.RenderHex,
                _      => (msg, p) => AnsiConsole.WriteLine(
                              System.Text.Encoding.UTF8.GetString(msg.Value ?? Array.Empty<byte>()))
            };

            total = await RunConsumeLoopAsync(storage, settings, partitions, offsets, render, ct).ConfigureAwait(false);
        }

        await CommitOffsetsIfNeededAsync(storage, settings, partitions, offsets).ConfigureAwait(false);

        if (!settings.NoColor)
            AnsiConsole.MarkupLine($"\n[grey]Received {total} message(s).[/]");

        return 0;
    }

    // ── Core polling loop ─────────────────────────────────────────────────────

    private static async Task<int> RunConsumeLoopAsync(
        IStreamStorageProvider storage,
        Settings settings,
        int[] partitions,
        Dictionary<int, long> offsets,
        Action<StoredMessage, int> render,
        CancellationToken ct)
    {
        int total = 0;
        try
        {
            while (!ct.IsCancellationRequested &&
                   (settings.Max <= 0 || total < settings.Max))
            {
                bool gotAny = false;

                foreach (var p in partitions)
                {
                    if (ct.IsCancellationRequested) break;
                    if (settings.Max > 0 && total >= settings.Max) break;

                    int batchSize = settings.Max > 0
                        ? Math.Min(100, settings.Max - total)
                        : 100;

                    IReadOnlyList<StoredMessage> msgs;
                    try   { msgs = await storage.ReadAsync(settings.Topic, p, offsets[p], batchSize, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException) { goto done; }
                    catch { msgs = Array.Empty<StoredMessage>(); }

                    foreach (var msg in msgs)
                    {
                        if (!PassesFilter(msg, settings.Filters)) continue;
                        render(msg, p);
                        offsets[p] = msg.Offset + 1;
                        total++;
                        if (settings.Max > 0 && total >= settings.Max) break;
                    }

                    if (msgs.Count > 0) gotAny = true;
                }

                if (!gotAny)
                    await Task.Delay(100, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { /* Ctrl-C or timeout — normal */ }

        done:
        return total;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static async Task<long> ResolveStartOffsetAsync(
        IStreamStorageProvider storage, Settings settings, int partition, CancellationToken ct)
    {
        if (settings.FromBeginning)
        {
            var earliest = await storage.GetEarliestOffsetAsync(settings.Topic, partition, ct).ConfigureAwait(false);
            return earliest >= 0 ? earliest : 0;
        }

        if (settings.FromOffset.HasValue)
            return settings.FromOffset.Value;

        if (settings.Group is not null)
        {
            try
            {
                var committed = await storage.GetCommittedOffsetAsync(
                    settings.Group, settings.Topic, partition, ct).ConfigureAwait(false);
                return committed >= 0 ? committed + 1 : 0;
            }
            catch { return 0; }
        }

        // Default: only new messages (tail mode)
        var latest = await storage.GetLatestOffsetAsync(settings.Topic, partition, ct).ConfigureAwait(false);
        return latest + 1;
    }

    private static async Task CommitOffsetsIfNeededAsync(
        IStreamStorageProvider storage, Settings settings,
        int[] partitions, Dictionary<int, long> offsets)
    {
        if (!settings.Commit || settings.Group is null) return;
        foreach (var p in partitions)
        {
            if (offsets[p] > 0)
            {
                try
                {
                    await storage.CommitOffsetAsync(
                        settings.Group, settings.Topic, p, offsets[p] - 1,
                        CancellationToken.None).ConfigureAwait(false);
                }
                catch { /* best-effort */ }
            }
        }
    }

    private static bool PassesFilter(StoredMessage msg, string[]? filters)
    {
        if (filters is null || filters.Length == 0) return true;
        foreach (var filter in filters)
        {
            var idx = filter.IndexOf('=');
            if (idx <= 0) continue;
            var key = filter[..idx].Trim();
            var val = filter[(idx + 1)..].Trim();

            bool match;
            if (key.Equals("eventType", StringComparison.OrdinalIgnoreCase))
                match = string.Equals(msg.EventType, val, StringComparison.OrdinalIgnoreCase);
            else if (key.Equals("key", StringComparison.OrdinalIgnoreCase))
                match = string.Equals(msg.Key, val, StringComparison.OrdinalIgnoreCase);
            else
                match = msg.Headers?.TryGetValue(key, out var hv) == true &&
                        string.Equals(hv, val, StringComparison.OrdinalIgnoreCase);

            if (!match) return false;
        }
        return true;
    }

    private static TimeSpan? ParseDuration(string? s)
    {
        if (string.IsNullOrEmpty(s) || s.Length < 2) return null;
        var unit = char.ToLowerInvariant(s[^1]);
        if (!int.TryParse(s.AsSpan(0, s.Length - 1), out var n)) return null;
        return unit switch
        {
            's' => TimeSpan.FromSeconds(n),
            'm' => TimeSpan.FromMinutes(n),
            'h' => TimeSpan.FromHours(n),
            _   => null
        };
    }
}
