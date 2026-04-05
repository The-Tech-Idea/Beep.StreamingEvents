using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Tracks the set of known subjects in the schema registry.
/// <para>
/// <see cref="ISchemaRegistry"/> does not expose a ListSubjectsAsync() method,
/// so this catalog is updated whenever a schema is registered via
/// <see cref="SchemaRegisterCommand"/> and provides subject enumeration for
/// <see cref="SchemaListCommand"/>.
/// </para>
/// </summary>
public sealed class SchemaSubjectCatalog : ISchemaSubjectCatalog
{
    private sealed record SubjectMeta(string Subject, DateTimeOffset LastUpdated, StreamSchemaFormat Format);

    private readonly ConcurrentDictionary<string, SubjectMeta> _subjects =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, SchemaRegistryCompatibilityMode> _modes =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Records that a schema was registered for <paramref name="subject"/>.</summary>
    public void Track(string subject, StreamSchemaFormat format)
    {
        _subjects[subject] = new SubjectMeta(subject, DateTimeOffset.UtcNow, format);
    }

    /// <summary>Records the compatibility mode set for a subject.</summary>
    public void SetMode(string subject, SchemaRegistryCompatibilityMode mode) =>
        _modes[subject] = mode;

    /// <summary>Returns the compatibility mode for a subject, or <see cref="SchemaRegistryCompatibilityMode.Backward"/> if not set.</summary>
    public SchemaRegistryCompatibilityMode GetMode(string subject) =>
        _modes.TryGetValue(subject, out var m) ? m : SchemaRegistryCompatibilityMode.Backward;

    /// <summary>All known subjects ordered alphabetically.</summary>
    public IReadOnlyList<string> ListSubjects() =>
        _subjects.Keys.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Last-updated timestamp for a subject, or null if unknown.</summary>
    public DateTimeOffset? GetLastUpdated(string subject) =>
        _subjects.TryGetValue(subject, out var m) ? m.LastUpdated : null;

    /// <summary>Format for a subject, or null if unknown.</summary>
    public StreamSchemaFormat? GetFormat(string subject) =>
        _subjects.TryGetValue(subject, out var m) ? m.Format : null;
}
