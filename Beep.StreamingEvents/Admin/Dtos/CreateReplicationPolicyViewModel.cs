using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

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
