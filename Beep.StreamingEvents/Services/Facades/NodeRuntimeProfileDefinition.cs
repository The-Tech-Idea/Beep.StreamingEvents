using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Immutable definition of a node's runtime configuration profile.</summary>
public sealed record NodeRuntimeProfileDefinition(
    string                 NodeId,
    string?                DisplayName,
    string                 Role,
    string                 StorageProvider,
    string?                StorageConnectionOrDataDir,
    bool                   ClusterEnabled,
    IReadOnlyList<string>? ClusterSeeds,
    int                    ReplicationFactor,
    bool                   HttpEnabled,
    int                    HttpPort,
    bool                   HealthEnabled);
