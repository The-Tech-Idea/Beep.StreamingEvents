using System.Collections.Generic;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Parameters for a storage restore operation.</summary>
public sealed record StorageRestoreRequest(
    IStreamStorageProvider Storage,
    string                 InputPath,
    bool                   DryRun    = false,
    bool                   Overwrite = false,
    IReadOnlyList<string>? Topics    = null);
