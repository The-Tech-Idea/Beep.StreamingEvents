using System.ComponentModel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;

namespace TheTechIdea.Beep.StreamandEvents.Console;

[Description("Export node configuration to JSON (stdout or file)")]
public sealed class NodeExportCommand : AsyncCommand<NodeExportCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--format <FORMAT>")]
        [Description("Output format: json (default)")]
        [DefaultValue("json")]
        public string Format { get; set; } = "json";

        [CommandOption("--output <FILE>")]
        [Description("Write output to this file instead of stdout")]
        public string? Output { get; set; }

        [CommandOption("--reveal-secrets")]
        [Description("Include secret values in the export (default: masked)")]
        public bool RevealSecrets { get; set; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        var config = PlatformHost.Services.GetRequiredService<IConfiguration>();
        var node   = PlatformHost.Services.GetRequiredService<IBeepStreamNode>();
        var cfg    = PlatformHost.Services.GetRequiredService<BeepStreamConfigFile>();

        var dict = config.AsEnumerable()
            .Where(kv => kv.Value is not null)
            .ToDictionary(
                kv => kv.Key,
                kv => (object?)(settings.RevealSecrets ? kv.Value : MaskIfSecret(kv.Key, kv.Value)));

        // Add a metadata block
        dict["_meta.exportedAt"]  = DateTime.UtcNow.ToString("o");
        dict["_meta.nodeId"]      = node.NodeId;
        dict["_meta.nodeStatus"]  = node.Status.ToString();
        dict["_meta.nodeRole"]    = node.Role.ToString();
        dict["_meta.secretsMasked"] = (!settings.RevealSecrets).ToString().ToLowerInvariant();

        var json = System.Text.Json.JsonSerializer.Serialize(dict,
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true });

        if (!string.IsNullOrWhiteSpace(settings.Output))
        {
            var dir = Path.GetDirectoryName(settings.Output);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(settings.Output, json);
            AnsiConsole.MarkupLine($"[green]✓[/] Config exported to [grey]{Markup.Escape(settings.Output)}[/]");
        }
        else
        {
            // Pipe-safe: write directly to stdout, no decoration
            System.Console.WriteLine(json);
        }

        return 0;
    }

    private static readonly HashSet<string> _secretWords =
        new(StringComparer.OrdinalIgnoreCase)
        { "password", "secret", "connstr", "connectionstring", "apikey", "token" };

    private static string? MaskIfSecret(string key, string? value) =>
        _secretWords.Any(w => key.Contains(w, StringComparison.OrdinalIgnoreCase)) ? "***" : value;
}
