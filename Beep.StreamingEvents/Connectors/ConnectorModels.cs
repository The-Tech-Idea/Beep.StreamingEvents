using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Connectors;

// ── Connector configuration ──────────────────────────────────────────────────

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

    // ── Convenience accessors ─────────────────────────────────────────────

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

// ── Connector record ─────────────────────────────────────────────────────────

/// <summary>
/// A single data record flowing through a connector pipeline.
/// Source connectors produce these; sink connectors consume them.
/// </summary>
public sealed class ConnectorRecord
{
    /// <summary>Optional record key (used for partitioning).</summary>
    public string Key { get; set; }

    /// <summary>Record payload.</summary>
    public byte[] Value { get; set; }

    /// <summary>Optional headers / metadata.</summary>
    public Dictionary<string, string> Headers { get; set; }

    /// <summary>Timestamp of the record at the source.</summary>
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Source-specific partition identifier (for offset tracking).</summary>
    public string SourcePartition { get; set; }

    /// <summary>Source-specific offset (for exactly-once semantics).</summary>
    public string SourceOffset { get; set; }
}

// ── Connector status enum ────────────────────────────────────────────────────

/// <summary>Lifecycle status of a connector instance.</summary>
public enum ConnectorStatus
{
    Unassigned = 0,
    Running    = 1,
    Paused     = 2,
    Failed     = 3,
    Stopped    = 4
}

// ── Connector state snapshot ─────────────────────────────────────────────────

/// <summary>
/// Runtime state snapshot for a deployed connector instance.
/// </summary>
public sealed class ConnectorState
{
    public string           Name              { get; set; } = string.Empty;
    public string           Type              { get; set; } = string.Empty;
    public string           Direction         { get; set; } = string.Empty; // "Source" or "Sink"
    public string           Topic             { get; set; } = string.Empty;
    public ConnectorStatus  Status            { get; set; }
    public int              TaskCount         { get; set; }
    public string           ErrorMessage      { get; set; }
    public DateTimeOffset?  LastActivity      { get; set; }
    public long             RecordsProcessed  { get; set; }
    public long             RecordsFailed     { get; set; }
    public DateTimeOffset?  StartedAt         { get; set; }
}
