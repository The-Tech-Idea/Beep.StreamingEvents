using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;

namespace TheTechIdea.Beep.StreamandEvents.Config;

/// <summary>
/// Serialises a <see cref="WizardState"/> to a <c>beep-node.json</c> file
/// that is compatible with the Phase-0 configuration schema expected by
/// <c>PlatformHost.Build()</c>.
/// </summary>
public static class NodeConfigWriter
{
    // ── Public entry points ───────────────────────────────────────────────────

    public static BeepStreamConfigFile BuildConfigFile(WizardState state)
        => NodeRuntimeProfileConfigMapper.BuildConfig(ToProfileDefinition(state));

    /// <summary>
    /// Builds the JSON document from <paramref name="state"/> and, unless
    /// <see cref="WizardState.DryRun"/> is <see langword="true"/>, writes it
    /// to <see cref="WizardState.ConfigOutputPath"/>.
    /// </summary>
    /// <param name="output">Optional callback for status/progress messages.</param>
    /// <returns>The JSON string that was (or would have been) written.</returns>
    public static async Task<string> WriteAsync(
        WizardState     state,
        Action<string>? output = null,
        CancellationToken ct   = default)
    {
        var config = BuildConfigFile(state);
        var json = config.ToJson();

        if (state.DryRun)
        {
            output?.Invoke($"(dry-run) Would write {state.ConfigOutputPath} ({CountLines(json)} lines)");
            return json;
        }

        var outputPath = Path.GetFullPath(state.ConfigOutputPath);
        await config.SaveJsonAsync(outputPath, ct).ConfigureAwait(false);

        output?.Invoke($"Written: {outputPath}");
        return json;
    }

    /// <summary>
    /// Returns a masked preview suitable for display in the wizard review step.
    /// Passwords in connection strings are replaced with <c>***</c>.
    /// </summary>
    public static string GetPreview(WizardState state)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"nodeId        : {state.NodeId}");
        sb.AppendLine($"role          : {state.Role}");
        sb.AppendLine($"storageProvider: {state.StorageProvider}");
        sb.AppendLine($"connectionString: {MaskPassword(state.StorageConnectionString)}");

        sb.AppendLine("topics        : managed via admin");

        sb.AppendLine($"cluster       : {(state.ClusterEnabled ? $"enabled — {string.Join(",", state.ClusterSeeds)}" : "disabled")}");
        sb.AppendLine($"http          : {(state.HttpEnabled ? $"enabled, port {state.HttpPort}" : "disabled")}");
        return sb.ToString().TrimEnd();
    }

    public static NodeRuntimeProfileDefinition ToProfileDefinition(WizardState state)
        => new(
            NodeId: state.NodeId,
            DisplayName: state.DisplayName,
            Role: state.Role,
            StorageProvider: state.StorageProvider,
            StorageConnectionOrDataDir: state.StorageConnectionString,
            ClusterEnabled: state.ClusterEnabled,
            ClusterSeeds: state.ClusterSeeds,
            ReplicationFactor: state.ReplicationFactor,
            HttpEnabled: state.HttpEnabled,
            HttpPort: state.HttpPort,
            HealthEnabled: state.HealthEnabled);

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static int ParseRetention(string raw)
    {
        if (int.TryParse(raw, out int days)) return days;
        return 7; // default
    }

    private static string MaskPassword(string connStr)
    {
        return Regex.Replace(
            connStr,
            @"(password\s*=\s*)[^;""']+",
            "$1***",
            RegexOptions.IgnoreCase);
    }

    private static int CountLines(string text) =>
        text.Count(c => c == '\n') + 1;
}
