using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Abstracts the schema subject catalog so consumers depend on the contract
/// rather than the concrete <see cref="SchemaSubjectCatalog"/>.
/// </summary>
public interface ISchemaSubjectCatalog
{
    void Track(string subject, StreamSchemaFormat format);
    void SetMode(string subject, SchemaRegistryCompatibilityMode mode);
    SchemaRegistryCompatibilityMode GetMode(string subject);
    IReadOnlyList<string> ListSubjects();
    DateTimeOffset? GetLastUpdated(string subject);
    StreamSchemaFormat? GetFormat(string subject);
}
