using System;
using System.Collections.Generic;
using System.Linq;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

internal static class RemoteNodeConfigEditScope
{
    public static readonly IReadOnlySet<string> InlineManagedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "node.id",
        "storage.provider",
        "storage.type",
        "storage.file.data.dir",
        "storage.sqlite.connection.string",
        "storage.litedb.connection.string",
        "storage.postgres.connection.string",
        "storage.sqlserver.connection.string",
        "storage.redis.connection.string",
        "cluster.enabled",
        "cluster.seeds",
        "cluster.replication.factor",
    };

    public static readonly IReadOnlySet<string> DialogManagedKeys = new HashSet<string>(InlineManagedKeys, StringComparer.OrdinalIgnoreCase)
    {
        "node.role",
        "node.metrics.port",
        "http.port",
        "http.enabled",
    };

    public static bool HasUnmanagedKeys(BeepStreamConfigFile? config, IReadOnlySet<string> managedKeys)
        => GetUnmanagedKeys(config, managedKeys).Count > 0;

    public static string BuildWarningMessage(BeepStreamConfigFile? config, IReadOnlySet<string> managedKeys, string prefix)
    {
        var unmanagedKeys = GetUnmanagedKeys(config, managedKeys);
        if (unmanagedKeys.Count == 0)
            return $"{prefix} Any additional persisted keys will stay untouched.";

        var preview = string.Join(", ", unmanagedKeys.Take(3));
        var remainder = unmanagedKeys.Count > 3 ? $" and {unmanagedKeys.Count - 3} more" : string.Empty;
        return $"{prefix} Additional persisted keys such as {preview}{remainder} are preserved but not editable in this form.";
    }

    private static IReadOnlyList<string> GetUnmanagedKeys(BeepStreamConfigFile? config, IReadOnlySet<string> managedKeys)
    {
        if (config is null)
            return Array.Empty<string>();

        return config.Properties.Keys
            .Select(BeepStreamConfigFile.NormalizeKey)
            .Where(static key => !string.IsNullOrWhiteSpace(key))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(key => !managedKeys.Contains(key))
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}