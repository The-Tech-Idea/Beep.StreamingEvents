using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Parameters for a storage backup operation.</summary>
public sealed record StorageBackupRequest(
    IStreamStorageProvider Storage,
    string                 OutputPath);
