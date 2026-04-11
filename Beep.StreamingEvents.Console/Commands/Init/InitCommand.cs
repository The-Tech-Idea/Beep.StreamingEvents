using Spectre.Console;
using Spectre.Console.Cli;
using Microsoft.Extensions.DependencyInjection;
using System.ComponentModel;
using TheTechIdea.Beep.StreamandEvents.Config;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;
using TheTechIdea.Beep.StreamandEvents.Console.Wizard;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Init;

/// <summary>
/// Interactive bootstrap wizard.  Creates beep-node.json (and optionally docker-compose.yml)
/// for a fresh node.
///
/// Usage modes:
///   beep-stream init                          — fully interactive
///   beep-stream init --preset dev             — legacy dev defaults
///   beep-stream init --preset local-quickstart — guided single-node defaults
///   beep-stream init --from topology.yaml     — read all values from a topology file
///   beep-stream init --dry-run                — preview files without writing
/// </summary>
[Description("Interactive setup wizard — configure a new Beep node")]
internal sealed class InitCommand : AsyncCommand<InitCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [Description("Start from a named preset such as 'local-quickstart', 'durable-local', 'small-team-cluster', 'existing-remote-cluster', 'dev', or 'prod'")]
        [CommandOption("--preset")]
        public string? Preset { get; init; }

        [Description("Read all settings from a topology YAML/JSON file (non-interactive)")]
        [CommandOption("--from")]
        public string? TopologyFile { get; init; }

        [Description("Also generate docker-compose.yml alongside the node config")]
        [CommandOption("--docker")]
        public bool Docker { get; init; }

        [Description("Preview all output without writing any files")]
        [CommandOption("--dry-run")]
        public bool DryRun { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken ct)
    {
        WizardState? state;
        bool interactive = true;

        // ── 1. Resolve initial state ───────────────────────────────────────────
        if (!string.IsNullOrEmpty(settings.TopologyFile))
        {
            if (!File.Exists(settings.TopologyFile))
            {
                AnsiConsole.MarkupLine($"[red]✗ Topology file not found: {Markup.Escape(settings.TopologyFile)}[/]");
                return 1;
            }

            try
            {
                state = TopologyFileReader.Read(settings.TopologyFile);
                AnsiConsole.MarkupLine($"[green]✓ Loaded topology from {Markup.Escape(settings.TopologyFile)}[/]");
            }
            catch (Exception ex)
            {
                AnsiConsole.MarkupLine($"[red]✗ Failed to read topology file: {Markup.Escape(ex.Message)}[/]");
                return 1;
            }

            interactive = false;
        }
        else if (!string.IsNullOrEmpty(settings.Preset))
        {
            state = WizardPresets.GetByName(settings.Preset);
            if (state is null)
            {
                AnsiConsole.MarkupLine(
                    $"[red]✗ Unknown preset '{Markup.Escape(settings.Preset)}'.[/] " +
                    $"Known: {string.Join(", ", WizardPresets.KnownPresets)}");
                return 1;
            }

            AnsiConsole.MarkupLine($"[grey]Using preset: [white]{settings.Preset}[/][/]");
            AnsiConsole.WriteLine();
            // Still run the wizard so missing fields (e.g. credentials in prod) are asked
            interactive = true;
        }
        else
        {
            state = new WizardState();
            interactive = true;
        }

        // ── 2. Apply CLI overrides ─────────────────────────────────────────────
        if (settings.Docker)
            state.GenerateDockerCompose = true;

        if (settings.DryRun)
            state.DryRun = true;

        // ── 3. Interactive wizard (if needed) ─────────────────────────────────
        if (interactive)
        {
            state = await WizardRunner.RunAsync(state, ct);

            // User confirmed abort inside the wizard
            if (state.DryRun && !settings.DryRun)
            {
                // Wizard set DryRun = true because user said "no" to writing
                return 0;
            }
        }

        // Force dry-run flag from CLI even if wizard would write
        if (settings.DryRun)
            state.DryRun = true;

        if (settings.Docker)
            state.GenerateDockerCompose = true;

        // ── 4. Write config ───────────────────────────────────────────────────
        AnsiConsole.WriteLine();
        try
        {
            var facade = PlatformHost.Services.GetRequiredService<INodeRuntimeProfileFacade>();
            var result = await facade.ApplyProfileAsync(
                new ApplyNodeRuntimeProfileRequest(
                    NodeConfigWriter.ToProfileDefinition(state),
                    state.ConfigOutputPath,
                    state.DryRun),
                ct).ConfigureAwait(false);

            if (!result.IsSuccess)
            {
                OperatorActionRenderer.RenderFailure(result, "Failed to write node config.");
                return 1;
            }

            OperatorActionRenderer.RenderWarnings(result);
            AnsiConsole.MarkupLine($"[green]✓[/] {Markup.Escape(result.Summary)}");
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]✗ Failed to write node config: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }

        // ── 5. Write docker-compose (optional) ────────────────────────────────
        if (state.GenerateDockerCompose)
        {
            try
            {
                await DockerComposeWriter.WriteAsync(state, msg => AnsiConsole.MarkupLine(msg), ct);
            }
            catch (Exception ex)
            {
                AnsiConsole.MarkupLine($"[yellow]⚠ docker-compose.yml failed: {Markup.Escape(ex.Message)}[/]");
                // Non-fatal — node.json was already written
            }
        }

        // ── 6. Optional: init storage schema ─────────────────────────────────
        if (state.InitStorage && !state.DryRun && NeedsStorageInit(state.StorageProvider))
        {
            AnsiConsole.MarkupLine("[grey]Running [white]storage init[/]…[/]");
            var exitCode = await CommandDispatch.RunAsync(["storage", "init"]);
            if (exitCode != 0)
            {
                AnsiConsole.MarkupLine("[yellow]⚠ storage init returned a non-zero exit code.[/]");
                // Non-fatal; user can run manually
            }
        }

        // ── 7. Next-steps banner ──────────────────────────────────────────────
        if (!state.DryRun)
            RenderNextSteps(state);

        return 0;
    }

    // ── Private helpers ─────────────────────────────────────────────────────

    /// <summary>
    /// Providers that require a schema-initialisation step before first use.
    /// Redis and inmemory are schema-free.
    /// </summary>
    private static bool NeedsStorageInit(string provider) =>
        provider is "sqlite" or "litedb" or "postgres" or "sqlserver";

    private static void RenderNextSteps(WizardState state)
    {
        var steps = new List<string>
        {
            $"[bold]Config.[/] Saved to: [grey]{Markup.Escape(Path.GetFullPath(state.ConfigOutputPath))}[/]",
            $"[bold]1.[/] Start the node:  [green]beep-stream node start[/]",
            $"[bold]2.[/] Check status:    [green]beep-stream node status[/]",
        };
        if (state.GenerateDockerCompose)
            steps.Add($"[bold]3.[/] Launch services: [green]docker compose up -d[/]");

        var body = string.Join("\n", steps);
        AnsiConsole.Write(new Panel(body)
        {
            Border = BoxBorder.Rounded,
            Header = new PanelHeader(" Next Steps "),
        });
    }
}
