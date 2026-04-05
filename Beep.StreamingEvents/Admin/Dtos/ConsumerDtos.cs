using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── Read DTOs ─────────────────────────────────────────────────────────────────

public sealed record ConsumerGroupSummaryDto
{
    public string                  GroupId     { get; init; } = string.Empty;
    public string                  State       { get; init; } = string.Empty; // Stable | Rebalancing | Empty
    public int                     MemberCount { get; init; }
    public long                    TotalLag    { get; init; }
    public IReadOnlyList<string>   Topics      { get; init; } = [];
}

public sealed record ConsumerGroupDetailDto
{
    public string                            GroupId       { get; init; } = string.Empty;
    public string                            State         { get; init; } = string.Empty;
    public int                               MemberCount   { get; init; }
    public long                              TotalLag      { get; init; }
    public IReadOnlyList<string>             Topics        { get; init; } = [];
    public IReadOnlyList<ConsumerMemberDto>  Members       { get; init; } = [];
    public IReadOnlyList<PartitionLagDto>    PartitionLags { get; init; } = [];
}

public sealed record ConsumerMemberDto
{
    public string                MemberId       { get; init; } = string.Empty;
    public string                ClientId       { get; init; } = string.Empty;
    public string                Host           { get; init; } = string.Empty;
    public IReadOnlyList<string> AssignedTopics { get; init; } = [];
}

public sealed record PartitionLagDto
{
    public string Topic           { get; init; } = string.Empty;
    public int    Partition       { get; init; }
    public long   CurrentOffset   { get; init; }
    public long   EndOffset       { get; init; }
    public long   Lag             { get; init; }
}

// ── Write view models ─────────────────────────────────────────────────────────

public sealed record ResetOffsetViewModel
{
    public string          GroupId   { get; set; } = string.Empty;
    public string          Topic     { get; set; } = string.Empty;
    public string          Target    { get; set; } = "Earliest"; // Earliest | Latest | SpecificOffset
    public long?           Offset    { get; set; }
    public DateTimeOffset? Timestamp { get; set; }
}

// ── Consumer group lag detail ─────────────────────────────────────────────────

public sealed record ConsumerGroupLagDetailDto(
    string GroupId,
    long TotalLag,
    IReadOnlyList<PartitionLagDto> Partitions);
