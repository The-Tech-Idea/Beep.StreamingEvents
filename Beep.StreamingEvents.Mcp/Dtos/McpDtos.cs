// ───────────────────────────────────────────────────────────────────────
//  Beep.StreamingEvents.Mcp — MCP & AI Integration DTOs
//  Moved from Beep.StreamingEvents core (Phase 11 refactor).
//  KvEntryDto lives in Admin.Dtos.KvObjectStoreDtos in the core library.
// ───────────────────────────────────────────────────────────────────────

using System.Collections.Generic;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Mcp.Dtos;

// ── MCP Server Info ───────────────────────────────────────────────────

public sealed class McpServerInfoDto
{
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string ProtocolVersion { get; set; } = "";
    public int ToolCount { get; set; }
    public int ResourceCount { get; set; }
    public int PromptCount { get; set; }
}

// ── MCP Tool Summary ──────────────────────────────────────────────────

public sealed class McpToolSummaryDto
{
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public IReadOnlyList<string>? RequiredParameters { get; set; }
}

// ── NL Query DTOs ─────────────────────────────────────────────────────

public sealed class NlQueryViewModel
{
    public string Question { get; set; } = "";
    public string? Context { get; set; }
}

public sealed class NlQueryResultDto
{
    public string Question { get; set; } = "";
    public string? SystemPrompt { get; set; }
    public string? SuggestedQl { get; set; }
    public bool CanAutoRun { get; set; }
    public QueryResultDto? ExecutionResult { get; set; }
    public string? ExecutionError { get; set; }
    public IReadOnlyList<NlTopicInfoDto>? AvailableTopics { get; set; }
}

public sealed class NlTopicInfoDto
{
    public string Name { get; set; } = "";
    public int PartitionCount { get; set; }
    public long MessageCount { get; set; }
}
