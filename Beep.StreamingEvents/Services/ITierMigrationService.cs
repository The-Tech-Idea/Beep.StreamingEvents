using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Models;
using TheTechIdea.Beep.StreamandEvents.Storage;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Abstracts tiered storage migration so consumers (e.g. <see cref="TieredReadRouter"/>,
/// <see cref="Admin.StreamingAdminService"/>) depend on the contract rather than the
/// concrete <see cref="TierMigrationService"/>.
/// </summary>
public interface ITierMigrationService
{
    // ── Lifecycle ────────────────────────────────────────────────────────
    Task RunAsync(CancellationToken ct = default);
    Task MigrateOnceAsync(CancellationToken ct = default);

    /// <summary>
    /// Rebuilds the in-memory tier index from the durable object store.
    /// Must be called during startup before the first read that may target warm/cold tiers.
    /// Safe to call concurrently with <see cref="TieredReadRouter"/> reads — cache misses
    /// fall back to the hot provider (R3-P4-03 Invariant D-3).
    /// </summary>
    Task RebuildTierIndexAsync(CancellationToken ct = default);

    // ── Queries ──────────────────────────────────────────────────────────
    TierMigrationService.TierDistribution GetTierDistribution(string topic);
    Task<IReadOnlyList<StoredMessage>> ReadFromTierAsync(SegmentTierInfo segment, long fromOffset, int maxCount, CancellationToken ct = default);
    void RegisterHotSegment(string topic, int partition, string segmentId, long startOffset, long endOffset, long sizeBytes, DateTimeOffset createdAt);

    /// <summary>
    /// Evicts a segment from the in-memory tier index.
    /// Called by <see cref="Services.RetentionEnforcementService"/> after deleting a segment
    /// from the object store so the index stays consistent (R3-P4-03 Gap G-3).
    /// </summary>
    bool EvictSegment(string topic, int partition, string segmentId);

    // ── Metrics ──────────────────────────────────────────────────────────
    // NOTE: All metric counters are per-process. They reset to zero on restart.
    // Operational dashboards must not treat these as lifetime cumulative values (R3-P4-03 Invariant C-2).
    bool IsRunning { get; }
    long TotalSegmentsMigrated { get; }
    long TotalBytesMigrated { get; }
    long TotalCyclesRun { get; }
    DateTimeOffset? LastCycleAt { get; }
    string? CurrentTopic { get; }
    string? CurrentTier { get; }

    // ── Tier index (used by TieredReadRouter) ────────────────────────────
    IReadOnlyDictionary<string, SegmentTierInfo> TierIndex { get; }
}
