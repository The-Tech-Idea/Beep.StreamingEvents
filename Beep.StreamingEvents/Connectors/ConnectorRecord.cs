using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Connectors;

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
