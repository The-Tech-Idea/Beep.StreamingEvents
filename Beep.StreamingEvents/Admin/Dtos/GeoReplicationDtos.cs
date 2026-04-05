using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── Read DTOs ─────────────────────────────────────────────────────────────────

public sealed record RemoteClusterDto
{
    public string   ClusterId         { get; init; } = string.Empty;
    public string   Endpoint          { get; init; } = string.Empty;
    public string   Region            { get; init; } = string.Empty;
    public string   Role              { get; init; } = string.Empty; // Primary | Mirror | Peer
    public string   HealthState       { get; init; } = string.Empty; // Healthy | Degraded | Unreachable | Unknown
    public DateTime LastHeartbeat     { get; init; }
    public double?  LastRoundTripMs   { get; init; }
    public int      ConsecutiveFailures { get; init; }
}

public sealed record ReplicationPolicyDto
{
    public string                PolicyName       { get; init; } = string.Empty;
    public string                SourceClusterId  { get; init; } = string.Empty;
    public string                TargetClusterId  { get; init; } = string.Empty;
    public string                Mode             { get; init; } = string.Empty; // ActivePassive | ActiveActive | Selective
    public string                ConflictStrategy { get; init; } = string.Empty;
    public IReadOnlyList<string> Topics           { get; init; } = [];
    public IReadOnlyList<string> ExcludeTopics    { get; init; } = [];
    public double                SyncIntervalMs   { get; init; }
    public int                   MaxBatchSize     { get; init; }
    public bool                  IsActive         { get; init; }
    public bool                  IsRunning        { get; init; }
}

public sealed record ReplicationStatusDto
{
    public string  PolicyName         { get; init; } = string.Empty;
    public long    MessagesReplicated { get; init; }
    public long    Errors             { get; init; }
    public long    Skipped            { get; init; }
    public long    BytesReplicated    { get; init; }
    public double  ThroughputPerSec   { get; init; }
    public TimeSpan Uptime            { get; init; }
}

// ── Write view models ────────────────────────────────────────────────────────

public sealed record RegisterClusterViewModel
{
    public string ClusterId { get; set; } = string.Empty;
    public string Endpoint  { get; set; } = string.Empty;
    public string Region    { get; set; } = string.Empty;
    public string Role      { get; set; } = "Primary"; // Primary | Mirror | Peer
    public string AuthToken { get; set; } = string.Empty;
}

public sealed record CreateReplicationPolicyViewModel
{
    public string       PolicyName       { get; set; } = string.Empty;
    public string       SourceClusterId  { get; set; } = string.Empty;
    public string       TargetClusterId  { get; set; } = string.Empty;
    public string       Mode             { get; set; } = "ActivePassive";
    public string       ConflictStrategy { get; set; } = "LastWriterWins";
    public List<string> Topics           { get; set; } = new();
    public List<string> ExcludeTopics    { get; set; } = new();
    public double       SyncIntervalMs   { get; set; } = 1000;
    public int          MaxBatchSize     { get; set; } = 1000;
}
