using System;

namespace TheTechIdea.Beep.StreamandEvents.Connectors;

/// <summary>
/// Marks a class as a connector for auto-discovery by <see cref="ConnectorManager"/>.
/// Applied to classes implementing <see cref="ISourceConnector"/> or <see cref="ISinkConnector"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class ConnectorAttribute : Attribute
{
    /// <summary>Short name used in configuration (e.g. "HttpWebhookSink").</summary>
    public string Name { get; }

    /// <summary>Direction: "Source" or "Sink".</summary>
    public string Direction { get; }

    /// <summary>Optional human-readable description.</summary>
    public string Description { get; set; }

    public ConnectorAttribute(string name, string direction)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Direction = direction ?? throw new ArgumentNullException(nameof(direction));
    }
}
