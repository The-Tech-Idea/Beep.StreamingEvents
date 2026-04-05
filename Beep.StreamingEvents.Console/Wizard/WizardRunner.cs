using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Config;

namespace TheTechIdea.Beep.StreamandEvents.Console.Wizard;

/// <summary>
/// Interactive 8-step bootstrap wizard.  Fills in a <see cref="WizardState"/> by asking
/// the user questions with Spectre.Console prompts.
///
/// Callers pass in an initial state (empty for full wizard; or a preset as a starting point).
/// Steps are skipped when the matching field was already filled by the preset.
/// </summary>
public static class WizardRunner
{
    private static readonly string[] _roles      = { "ControllerBroker", "Broker", "Replica" };
    private static readonly string[] _providers  = { "sqlite", "litedb", "postgres", "sqlserver", "redis", "inmemory" };

    // ──────────────────────────────────────────────────────────────────────────

    public static async Task<WizardState> RunAsync(
        WizardState? seed = null, CancellationToken ct = default)
    {
        var state = seed ?? new WizardState();

        RenderWelcome();

        // Press Enter to begin
        AnsiConsole.MarkupLine("[grey]Press [white]Enter[/] to begin or [white]Ctrl-C[/] to abort.[/]");
        AnsiConsole.Console.Input.ReadKey(true);

        AnsiConsole.WriteLine();

        // ── Step 2 — Node Identity ────────────────────────────────────────────
        AnsiConsole.MarkupLine("[bold underline aqua]Step 1 — Node Identity[/]");
        state.NodeId = AskString("Node ID", state.NodeId);
        state.DisplayName = AskString("Display Name", state.DisplayName);
        state.Role = AskChoice("Node Role", _roles, state.Role);
        AnsiConsole.WriteLine();

        // ── Step 3 — Storage ──────────────────────────────────────────────────
        AnsiConsole.MarkupLine("[bold underline aqua]Step 2 — Storage Provider[/]");
        state.StorageProvider = AskChoice("Storage provider", _providers, state.StorageProvider,
            descriptionMap: new()
            {
                { "sqlite",    "local file — great for dev" },
                { "litedb",    "embedded document store" },
                { "postgres",  "production-grade relational" },
                { "sqlserver", "Microsoft SQL Server" },
                { "redis",     "in-memory, fast" },
                { "inmemory",  "no persistence, testing only" },
            });

        state.StorageConnectionString = await AskConnectionStringAsync(state.StorageProvider, state.StorageConnectionString, ct);
        AnsiConsole.WriteLine();

        // ── Step 4 — Topics ───────────────────────────────────────────────────
        AnsiConsole.MarkupLine("[bold underline aqua]Step 3 — Initial Topics[/]");
        bool addTopics = state.Topics.Count == 0
            && AnsiConsole.Confirm("Create initial topics?", defaultValue: true);

        if (addTopics)
        {
            while (true)
            {
                var name = AnsiConsole.Ask<string>("  Topic name (blank to finish) › ").Trim();
                if (string.IsNullOrEmpty(name)) break;

                int parts     = AnsiConsole.Ask<int>  ("  Partitions", 1);
                var retention = AnsiConsole.Ask<string>("  Retention (days)", "7");
                state.Topics.Add(new TopicDefinition { TopicName = name, Partitions = parts, RetentionDays = retention });
            }
        }
        AnsiConsole.WriteLine();

        // ── Step 5 — Cluster ──────────────────────────────────────────────────
        AnsiConsole.MarkupLine("[bold underline aqua]Step 4 — Cluster Mode[/]");
        if (!state.ClusterEnabled)
            state.ClusterEnabled = AnsiConsole.Confirm("Enable cluster mode?", defaultValue: false);

        if (state.ClusterEnabled)
        {
            var seedsRaw = AnsiConsole.Ask<string>(
                "  Seed node addresses (comma-separated, e.g. node-02:9090,node-03:9090)");
            state.ClusterSeeds = seedsRaw
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .ToList();
            state.ReplicationFactor = AnsiConsole.Ask<int>("  Replication factor", state.ReplicationFactor);
        }
        AnsiConsole.WriteLine();

        // ── Step 6 — HTTP ─────────────────────────────────────────────────────
        AnsiConsole.MarkupLine("[bold underline aqua]Step 5 — HTTP / Observability[/]");
        state.HttpEnabled = AnsiConsole.Confirm("Enable HTTP metrics server?", state.HttpEnabled);
        if (state.HttpEnabled)
        {
            state.HttpPort    = AnsiConsole.Ask<int> ("  Port", state.HttpPort);
            state.HealthEnabled = AnsiConsole.Confirm("  Expose /health endpoint?", state.HealthEnabled);
        }
        AnsiConsole.WriteLine();

        // ── Step 7 — Docker Compose ───────────────────────────────────────────
        AnsiConsole.MarkupLine("[bold underline aqua]Step 6 — Docker Compose[/]");
        state.GenerateDockerCompose = AnsiConsole.Confirm("Generate docker-compose.yml?", defaultValue: false);
        if (state.GenerateDockerCompose)
            state.DockerComposeOutputPath = AnsiConsole.Ask<string>("  Output path", state.DockerComposeOutputPath);
        AnsiConsole.WriteLine();

        // ── Step 8 — Review + Write ───────────────────────────────────────────
        AnsiConsole.MarkupLine("[bold underline aqua]Step 7 — Review[/]");
        RenderReview(state);

        bool confirmed = AnsiConsole.Confirm("Write these files?", defaultValue: true);
        if (!confirmed)
        {
            AnsiConsole.MarkupLine("[yellow]Aborted — no files written.[/]");
            // Return the state anyway; InitCommand decides what to do
            state.DryRun = true;
        }

        return state;
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    private static void RenderWelcome()
    {
        var panel = new Panel(
            "[white]This wizard will guide you through configuring your streaming node.\n" +
            "It will create: [bold]beep-node.json[/] (and optionally [bold]docker-compose.yml[/])[/]"
        )
        {
            Border = BoxBorder.Double,
            Header = new PanelHeader("[bold aqua] Beep Streaming Platform — Quick Setup Wizard [/]"),
        };
        AnsiConsole.Write(panel);
        AnsiConsole.WriteLine();
    }

    private static void RenderReview(WizardState state)
    {
        var preview = NodeConfigWriter.GetPreview(state);
        var panel = new Panel(Markup.Escape(preview))
        {
            Border = BoxBorder.Rounded,
            Header = new PanelHeader($" {Markup.Escape(state.ConfigOutputPath)} "),
        };
        AnsiConsole.Write(panel);
        AnsiConsole.WriteLine();
    }

    private static string AskString(string prompt, string defaultValue)
    {
        var raw = AnsiConsole.Ask($"  {prompt}", defaultValue);
        return string.IsNullOrWhiteSpace(raw) ? defaultValue : raw.Trim();
    }

    private static string AskChoice(
        string prompt, string[] choices, string current,
        Dictionary<string, string>? descriptionMap = null)
    {
        var sel = new SelectionPrompt<string>()
            .Title($"  [bold]{prompt}[/]")
            .AddChoices(choices);

        if (descriptionMap != null)
            sel.UseConverter(c => descriptionMap.TryGetValue(c, out var d) ? $"{c,-12} [grey]({d})[/]" : c);

        // Pre-select current value if valid
        if (choices.Contains(current, StringComparer.OrdinalIgnoreCase))
            sel.HighlightStyle(new Style(Color.Aqua));

        return AnsiConsole.Prompt(sel); // Spectre returns original item, not converter string
    }

    private static async Task<string> AskConnectionStringAsync(
        string provider, string current, CancellationToken ct)
    {
        switch (provider)
        {
            case "sqlite":
                return AnsiConsole.Ask("  SQLite file path", string.IsNullOrEmpty(current) ? "./beep-data/node.db" : current);

            case "litedb":
                return AnsiConsole.Ask("  LiteDB file path", string.IsNullOrEmpty(current) ? "./beep-data/node.litedb" : current);

            case "inmemory":
                return "inmemory";

            case "postgres":
                return await AskAndTestConnectionAsync(provider, current,
                    () =>
                    {
                        var host  = AnsiConsole.Ask<string>("  Host", "localhost");
                        var port  = AnsiConsole.Ask<int>("  Port", 5432);
                        var db    = AnsiConsole.Ask<string>("  Database", "beep");
                        var user  = AnsiConsole.Ask<string>("  Username", "beep");
                        var pwd   = AnsiConsole.Prompt(new TextPrompt<string>("  Password:").Secret());
                        return $"Host={host};Port={port};Database={db};Username={user};Password={pwd}";
                    }, ct);

            case "sqlserver":
                return await AskAndTestConnectionAsync(provider, current,
                    () =>
                    {
                        var server = AnsiConsole.Ask<string>("  Server", "localhost");
                        var db     = AnsiConsole.Ask<string>("  Database", "beep");
                        var useIntegrated = AnsiConsole.Confirm("  Use Integrated Security?", defaultValue: false);
                        if (useIntegrated)
                            return $"Server={server};Database={db};Integrated Security=true;TrustServerCertificate=true";
                        var pwd = AnsiConsole.Prompt(new TextPrompt<string>("  Password:").Secret());
                        return $"Server={server};Database={db};User Id=sa;Password={pwd};TrustServerCertificate=true";
                    }, ct);

            case "redis":
                return await AskAndTestConnectionAsync(provider, current,
                    () => AnsiConsole.Ask<string>("  Connection string", "localhost:6379"),
                    ct);

            default:
                return AnsiConsole.Ask("  Connection string", current);
        }
    }

    private static async Task<string> AskAndTestConnectionAsync(
        string provider,
        string current,
        Func<string> promptFn,
        CancellationToken ct)
    {
        while (true)
        {
            var connStr = promptFn();
            if (await ConnectionTester.TestWithOutputAsync(provider, connStr, msg => AnsiConsole.MarkupLine(msg), ct))
                return connStr;

            bool retry = AnsiConsole.Confirm("  Retry?", defaultValue: true);
            if (!retry)
                return string.IsNullOrEmpty(current) ? connStr : current;
        }
    }
}
