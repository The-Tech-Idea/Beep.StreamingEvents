using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Storage;

[FeatureState]
public sealed record StorageState
{
    public bool                                IsLoading        { get; init; } = false;
    public bool                                IsCompacting     { get; init; } = false;
    public bool                                IsMigrating      { get; init; } = false;
    public string?                             Error            { get; init; }
    public IReadOnlyList<StorageProviderDto>   Providers        { get; init; } = [];
    public IReadOnlyList<SegmentInfoDto>        Segments         { get; init; } = [];
    public RetentionMetricsDto?                 RetentionMetrics { get; init; }
    public IReadOnlyList<BackupInfoDto>          BackupHistory    { get; init; } = [];
    public MigrationProgressDto?               MigrationProgress { get; init; }
    public string                              SelectedTopic    { get; init; } = string.Empty;
    public int                                 SelectedPartition { get; init; } = 0;
}

