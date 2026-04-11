using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Point-in-time snapshot of a node's effective runtime configuration profile.</summary>
public sealed record NodeRuntimeProfileSnapshot(
    string                NodeId,
    string?               DisplayName,
    string?               Role,
    string                StorageProvider,
    string?               StorageConnectionOrDataDir,
    bool                  ClusterEnabled,
    IReadOnlyList<string> ClusterSeeds,
    int                   ReplicationFactor,
    bool                  HttpEnabled,
    int?                  HttpPort,
    bool                  HealthEnabled,
    string?               ConfigPath,
    string?               PreviewJson         = null,
    bool                  RequiresRestart     = false,
    IReadOnlyList<string>? EffectiveSources   = null);
