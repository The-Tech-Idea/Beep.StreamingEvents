using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ReplicationPolicyDto
{
    public string                PolicyName       { get; init; } = string.Empty;
    public string                SourceClusterId  { get; init; } = string.Empty;
    public string                TargetClusterId  { get; init; } = string.Empty;
    public string                Mode             { get; init; } = string.Empty;
    public string                ConflictStrategy { get; init; } = string.Empty;
    public IReadOnlyList<string> Topics           { get; init; } = [];
    public IReadOnlyList<string> ExcludeTopics    { get; init; } = [];
    public double                SyncIntervalMs   { get; init; }
    public int                   MaxBatchSize     { get; init; }
    public bool                  IsActive         { get; init; }
    public bool                  IsRunning        { get; init; }
}
