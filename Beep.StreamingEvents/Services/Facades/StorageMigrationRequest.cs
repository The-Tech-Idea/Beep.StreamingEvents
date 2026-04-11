using System.Collections.Generic;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Parameters for a storage migration operation.</summary>
public sealed record StorageMigrationRequest(
    IStreamStorageProvider        Source,
    IStreamStorageProvider        Destination,
    IReadOnlyList<string>?        Topics        = null,
    int                           BatchSize     = 500,
    bool                          Verify        = false,
    string?                       CheckpointPath = null);
