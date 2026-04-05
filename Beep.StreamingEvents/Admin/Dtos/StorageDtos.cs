using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── Read DTOs ─────────────────────────────────────────────────────────────────

public sealed record StorageProviderDto
{
    public string ProviderId                          { get; init; } = string.Empty;
    public string ProviderType                        { get; init; } = string.Empty;
    public string ProviderName                        { get; init; } = string.Empty;
    public string Status                              { get; init; } = string.Empty;
    public bool   IsActive                            { get; init; }
    public bool   IsHealthy                           { get; init; }
    public bool   IsConfigured                        { get; init; }
    public long   TotalSizeBytes                      { get; init; }
    public long   FreeSizeBytes                       { get; init; }
    public int    SegmentCount                        { get; init; }
    public string DataDirectory                       { get; init; } = string.Empty;
    public IReadOnlyDictionary<string, string> Config  { get; init; } = new Dictionary<string, string>();
}

public sealed record SegmentInfoDto
{
    public string          FileName        { get; init; } = string.Empty;
    public long            SizeBytes       { get; init; }
    public DateTimeOffset? OldestMessageAt { get; init; }
    public DateTimeOffset? NewestMessageAt { get; init; }
    public string          Topic           { get; init; } = string.Empty;
    public int             Partition       { get; init; }
    public string          CurrentTier     { get; init; } = "Hot";
    public DateTimeOffset? MigratedAt      { get; init; }
    public string?         TierLocation    { get; init; }
    public bool            IsCompressed    { get; init; }
}

public sealed record MigrationProgressDto
{
    public string MigrationId          { get; init; } = string.Empty;
    public string SourceProvider       { get; init; } = string.Empty;
    public string TargetProvider       { get; init; } = string.Empty;
    public int    ProgressPercent      { get; init; }
    public string Status               { get; init; } = string.Empty; // Running | Completed | Aborted | DryRun
    public string CurrentTopic         { get; init; } = string.Empty;
    public int    CurrentPartition     { get; init; }
    public int    EstimatedSecondsLeft { get; init; }
}

public sealed record BackupInfoDto
{
    public string          BackupId    { get; init; } = string.Empty;
    public DateTimeOffset  Timestamp   { get; init; }
    public long            SizeBytes   { get; init; }
    public string          Status      { get; init; } = string.Empty;
    public string?         DownloadUrl { get; init; }
    public string?         Scope       { get; init; }
}

// ── Write view models ─────────────────────────────────────────────────────────

public sealed record SwitchStorageProviderViewModel
{
    public string ProviderName       { get; set; } = string.Empty;
    public string ConnectionString   { get; set; } = string.Empty;
    public bool   GracefulShutdown   { get; set; }
}

public sealed record StorageMigrationViewModel
{
    public string  SourceProviderName     { get; set; } = string.Empty;
    public string  TargetProviderName     { get; set; } = string.Empty;
    public string  TargetConnectionString { get; set; } = string.Empty;
    public bool    DryRun                 { get; set; }
    public string? Strategy               { get; set; }
}

public sealed record BackupRequestViewModel
{
    public string  StoragePath   { get; set; } = string.Empty;
    public string? Label         { get; set; }
    public string? Scope         { get; set; }
    public string? Compression   { get; set; }
    public string? Destination   { get; set; }
}

public sealed record RestoreRequestViewModel
{
    public string  BackupId         { get; set; } = string.Empty;
    public string? RestoreMode      { get; set; }
    public string? TargetProviderId { get; set; }
    public bool    DryRun           { get; set; }
}

// ── Tiered storage DTOs ───────────────────────────────────────────────────────

public sealed record TierDistributionDto
{
    public string Topic                       { get; init; } = string.Empty;
    public int    HotSegments                 { get; init; }
    public long   HotSizeBytes               { get; init; }
    public int    WarmSegments                { get; init; }
    public long   WarmSizeBytes              { get; init; }
    public int    ColdSegments                { get; init; }
    public long   ColdSizeBytes              { get; init; }
    public int    ArchiveSegments             { get; init; }
    public long   ArchiveSizeBytes           { get; init; }
}

public sealed record TierMigrationStatusDto
{
    public bool            IsRunning            { get; init; }
    public long            TotalSegmentsMigrated { get; init; }
    public long            TotalBytesMigrated   { get; init; }
    public long            TotalCyclesRun       { get; init; }
    public DateTimeOffset? LastCycleAt          { get; init; }
    public string?         CurrentTopic         { get; init; }
    public string?         CurrentTier          { get; init; }
}

public sealed record TierConfigDto
{
    public string  Level                { get; init; } = string.Empty;
    public long    AgeThresholdMs       { get; init; }
    public string  ProviderName         { get; init; } = string.Empty;
    public string? BucketName           { get; init; }
    public bool    CompressOnMigrate    { get; init; } = true;
    public string  CompressionAlgorithm { get; init; } = "gzip";
}

public sealed record SetTieredStorageViewModel
{
    public bool            Enabled  { get; set; }
    public TierConfigDto?  Warm     { get; set; }
    public TierConfigDto?  Cold     { get; set; }
    public TierConfigDto?  Archive  { get; set; }
}

// ── Retention metrics ─────────────────────────────────────────────────────────

public sealed record RetentionMetricsDto(
    long TotalSegmentsDeleted,
    long TotalBytesFreed,
    long TotalCyclesRun);

// ── Tier overview ─────────────────────────────────────────────────────────────

public sealed record TierOverviewDto(
    TierMigrationStatusDto Status,
    IReadOnlyList<TopicTierSummaryDto> TopicSummaries);

public sealed record TopicTierSummaryDto(
    string TopicName,
    int HotSegments, long HotSizeBytes,
    int WarmSegments, long WarmSizeBytes,
    int ColdSegments, long ColdSizeBytes,
    int ArchiveSegments, long ArchiveSizeBytes);

// ── Migration verification ────────────────────────────────────────────────────

public sealed record MigrationVerificationDto(
    bool IsValid,
    int TopicsChecked,
    IReadOnlyList<string> MismatchedTopics,
    string? ErrorMessage);
