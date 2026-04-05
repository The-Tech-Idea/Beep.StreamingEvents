// ───────────────────────────────────────────────────────────────────────
//  Beep.StreamingEvents.Mcp — IMcpAdminService
//  Interface for the MCP/AI integration layer over IStreamingAdminService.
//  Separated from the core streaming library (Phase 11 refactor).
// ───────────────────────────────────────────────────────────────────────

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Mcp.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Mcp;

/// <summary>
/// MCP / AI integration bridge over the streaming admin service.
/// Inject this alongside <see cref="IStreamingAdminService"/> in API endpoint
/// classes that need to expose MCP server metadata, tool lists, or natural
/// language query support to AI agents.
/// </summary>
public interface IMcpAdminService
{
    /// <summary>Wire the MCP server and NL bridge; must be called once at startup.</summary>
    void SetMcpServices(BeepMcpServer mcpServer, NaturalLanguageQueryBridge nlBridge);

    /// <summary>Returns metadata about the running MCP server (name, version, capability counts).</summary>
    Task<OperationResult<McpServerInfoDto>> GetMcpServerInfoAsync(CancellationToken ct = default);

    /// <summary>Lists all MCP tools available to AI agents with their parameter schemas.</summary>
    Task<OperationResult<IReadOnlyList<McpToolSummaryDto>>> ListMcpToolsAsync(CancellationToken ct = default);

    /// <summary>Translates a natural language question into BeepQL and optionally executes it.</summary>
    Task<OperationResult<NlQueryResultDto>> NaturalLanguageQueryAsync(
        string question, string? context = null, CancellationToken ct = default);
}
