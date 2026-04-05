using System.ComponentModel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;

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
        var config = PlatformHost.Services.GetRequiredService<IConfiguration>();

        if (settings.Format.Equals("json", StringComparison.OrdinalIgnoreCase))
        {
            var dict = config.AsEnumerable()
                .Where(kv => kv.Value is not null)
                .ToDictionary(
                    kv => kv.Key,
                    kv => settings.RevealSecrets ? kv.Value : MaskIfSecret(kv.Key, kv.Value));

            var json = System.Text.Json.JsonSerializer.Serialize(dict,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            System.Console.WriteLine(json);
        }
        else
        {
            AnsiConsole.Write(NodeStatusRenderer.BuildConfigTable(config, maskSecrets: !settings.RevealSecrets));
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
        var homeBeepDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".beep");
        Directory.CreateDirectory(homeBeepDir);

        var path = Path.Combine(homeBeepDir, "beep-node.json");

        // Load existing JSON or start fresh
        Dictionary<string, object?> doc;
        if (File.Exists(path))
        {
            var raw = await File.ReadAllTextAsync(path);
            doc = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object?>>(raw)
                  ?? new Dictionary<string, object?>();
        }
        else
        {
            doc = new Dictionary<string, object?>();
        }

        doc[settings.Key] = settings.Value;

        var json = System.Text.Json.JsonSerializer.Serialize(doc,
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(path, json);

        AnsiConsole.MarkupLine(
            $"[green]✓[/] Set [bold]{Markup.Escape(settings.Key)}[/] = [aqua]{Markup.Escape(settings.Value)}[/]");
        AnsiConsole.MarkupLine($"[grey]Saved to {Markup.Escape(path)}[/]");
        AnsiConsole.MarkupLine("[grey]Note: some changes require a node restart.[/]");
        return 0;
    }
}
