using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Config;

/// <summary>
/// Serialises a <see cref="WizardState"/> to a <c>beep-node.json</c> file
/// that is compatible with the Phase-0 configuration schema expected by
/// <c>PlatformHost.Build()</c>.
/// </summary>
public static class NodeConfigWriter
{
    private static readonly JsonSerializerOptions _json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // ── Public entry points ───────────────────────────────────────────────────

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
        var doc  = Build(state);
        var json = JsonSerializer.Serialize(doc, _json);

        if (state.DryRun)
        {
            output?.Invoke($"(dry-run) Would write {state.ConfigOutputPath} ({CountLines(json)} lines)");
            return json;
        }

        var outputPath = Path.GetFullPath(state.ConfigOutputPath);
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        await File.WriteAllTextAsync(outputPath, json, Encoding.UTF8, ct).ConfigureAwait(false);

        // Restrict permissions on Unix so the config (which may contain credentials) is user-only
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                File.SetUnixFileMode(outputPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            catch { /* best-effort — some file systems don't support this */ }
        }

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

    // ── Document builder ──────────────────────────────────────────────────────

    private static Dictionary<string, object?> Build(WizardState state)
    {
        var storageSection = new Dictionary<string, object?>
        {
            [state.StorageProvider] = new Dictionary<string, object?>
            {
                ["connectionString"] = state.StorageConnectionString
            }
        };

        var clusterSection = new Dictionary<string, object?>
        {
            ["enabled"]           = state.ClusterEnabled,
            ["seeds"]             = state.ClusterSeeds,
            ["replicationFactor"] = state.ReplicationFactor
        };

        var httpSection = new Dictionary<string, object?>
        {
            ["enabled"] = state.HttpEnabled,
            ["port"]    = state.HttpPort,
            ["health"]  = state.HealthEnabled
        };

        return new Dictionary<string, object?>
        {
            ["nodeId"]          = state.NodeId,
            ["displayName"]     = state.DisplayName,
            ["role"]            = state.Role,
            ["storageProvider"] = state.StorageProvider,
            ["storage"]         = storageSection,
            ["cluster"]         = clusterSection,
            ["http"]            = httpSection
        };
    }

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
