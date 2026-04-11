using System.ComponentModel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;

namespace TheTechIdea.Beep.StreamandEvents.Console;

// ── beep-stream node config show ─────────────────────────────────────────────

[Description("Print fully-resolved node configuration")]
public sealed class NodeConfigShowCommand : AsyncCommand<NodeConfigShowCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--format <FORMAT>")]
        [Description("Output format: table (default), json")]
        [DefaultValue("table")]
        public string Format { get; set; } = "table";

        [CommandOption("--reveal-secrets")]
        [Description("Show secret values instead of masking them")]
        public bool RevealSecrets { get; set; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var config = PlatformHost.Services.GetRequiredService<BeepStreamConfigFile>();
        var hostConfiguration = PlatformHost.Services.GetRequiredService<IConfiguration>();
        var diagnostics = ConsoleConfigDiagnostics.Describe(hostConfiguration, config.Properties);
        var effectiveSources = diagnostics.ToDisplayMap();

        foreach (var warning in diagnostics.Warnings)
            AnsiConsole.MarkupLine($"[yellow]{Markup.Escape(warning)}[/]");

        if (settings.Format.Equals("json", StringComparison.OrdinalIgnoreCase))
        {
            var dict = config.Properties
                .Where(kv => kv.Value is not null)
                .ToDictionary(
                    kv => kv.Key,
                    kv => (object?)(settings.RevealSecrets ? kv.Value : MaskIfSecret(kv.Key, kv.Value)),
                    StringComparer.OrdinalIgnoreCase);

            dict["_meta"] = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["effectiveSources"] = effectiveSources,
                ["warnings"] = diagnostics.Warnings,
                ["sourceLayers"] = diagnostics.Layers.Select(layer => new
                {
                    source = layer.Label,
                    status = layer.State.ToString().ToLowerInvariant(),
                    winningKeys = layer.WinningKeys,
                }).ToArray(),
            };

            var json = System.Text.Json.JsonSerializer.Serialize(dict,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            System.Console.WriteLine(json);
        }
        else
        {
            AnsiConsole.Write(NodeStatusRenderer.BuildConfigTable(
                config.Properties,
                maskSecrets: !settings.RevealSecrets,
                effectiveSources: effectiveSources));

            if (diagnostics.Layers.Count > 0)
                AnsiConsole.Write(NodeStatusRenderer.BuildConfigSourceTable(diagnostics.Layers));
        }

        await Task.CompletedTask;
        return 0;
    }

    private static readonly HashSet<string> _secretWords =
        new(StringComparer.OrdinalIgnoreCase)
        { "password", "secret", "connstr", "connectionstring", "apikey", "token" };

    private static string? MaskIfSecret(string key, string? value) =>
        _secretWords.Any(w => key.Contains(w, StringComparison.OrdinalIgnoreCase)) ? "***" : value;
}

// ── beep-stream node config set <key> <value> ─────────────────────────────────

[Description("Patch one config key in the user config file")]
public sealed class NodeConfigSetCommand : AsyncCommand<NodeConfigSetCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<key>")]
        [Description("Config key to update (e.g. nodeId, storageProvider)")]
        public string Key { get; set; } = "";

        [CommandArgument(1, "<value>")]
        [Description("New value for the key")]
        public string Value { get; set; } = "";
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var facade = PlatformHost.Services.GetRequiredService<INodeRuntimeProfileFacade>();
        var result = await facade.SetValueAsync(
            new SetNodeRuntimeConfigValueRequest(settings.Key, settings.Value),
            cancellationToken).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            OperatorActionRenderer.RenderFailure(result, "Config update failed.");
            return 1;
        }

        OperatorActionRenderer.RenderWarnings(result);
        AnsiConsole.MarkupLine($"[green]✓[/] {Markup.Escape(result.Summary)}");
        return 0;
    }
}
