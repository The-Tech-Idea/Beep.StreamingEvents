using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record StorageProviderDto
{
    public string                              ProviderId    { get; init; } = string.Empty;
    public string                              ProviderType  { get; init; } = string.Empty;
    public string                              ProviderName  { get; init; } = string.Empty;
    public string                              Status        { get; init; } = string.Empty;
    public bool                                IsActive      { get; init; }
    public bool                                IsHealthy     { get; init; }
    public bool                                IsConfigured  { get; init; }
    public long                                TotalSizeBytes { get; init; }
    public long                                FreeSizeBytes  { get; init; }
    public int                                 SegmentCount  { get; init; }
    public string                              DataDirectory { get; init; } = string.Empty;
    public IReadOnlyDictionary<string, string> Config        { get; init; } = new Dictionary<string, string>();
}
