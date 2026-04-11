using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Connectors;

/// <summary>
/// Configuration for a connector instance — covers both source and sink connectors.
/// </summary>
public sealed class ConnectorConfig
{
    /// <summary>Unique name for this connector instance.</summary>
    public string ConnectorName { get; set; } = string.Empty;

    /// <summary>Fully-qualified connector class name or short alias (e.g. "HttpWebhookSink").</summary>
    public string ConnectorClass { get; set; } = string.Empty;

    /// <summary>Topic to write into (source connector) or read from (sink connector).</summary>
    public string Topic { get; set; } = string.Empty;

    /// <summary>Maximum parallel tasks for this connector. Default: 1.</summary>
    public int TasksMax { get; set; } = 1;

    /// <summary>Connector-specific key-value properties.</summary>
    public Dictionary<string, string> Properties { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Try to get a typed string property.</summary>
    public string GetString(string key, string defaultValue = null)
        => Properties.TryGetValue(key, out var v) ? v : defaultValue;

    /// <summary>Try to get a typed int property.</summary>
    public int GetInt(string key, int defaultValue = 0)
        => Properties.TryGetValue(key, out var v) && int.TryParse(v, out var n) ? n : defaultValue;

    /// <summary>Try to get a typed long property.</summary>
    public long GetLong(string key, long defaultValue = 0)
        => Properties.TryGetValue(key, out var v) && long.TryParse(v, out var n) ? n : defaultValue;

    /// <summary>Try to get a typed bool property.</summary>
    public bool GetBool(string key, bool defaultValue = false)
        => Properties.TryGetValue(key, out var v) ? v.Equals("true", StringComparison.OrdinalIgnoreCase) : defaultValue;

    /// <summary>Try to get a typed TimeSpan (milliseconds) property.</summary>
    public TimeSpan GetTimeSpan(string key, TimeSpan defaultValue = default)
        => Properties.TryGetValue(key, out var v) && long.TryParse(v, out var ms) ? TimeSpan.FromMilliseconds(ms) : defaultValue;
}
