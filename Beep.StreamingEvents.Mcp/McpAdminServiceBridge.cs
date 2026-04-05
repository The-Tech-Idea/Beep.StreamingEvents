// ───────────────────────────────────────────────────────────────────────
//  Beep.StreamingEvents.Mcp — McpAdminServiceBridge
//  Standalone (non-partial) bridge that replaces the partial-class methods
//  that previously lived in StreamingAdminService.Mcp.cs inside the core
//  library.  Separated to keep the streaming engine free of MCP concerns.
// ───────────────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Mcp.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Mcp;

/// <summary>
/// Bridges MCP / AI integration calls over an <see cref="IStreamingAdminService"/>.
/// Register as a singleton alongside <see cref="IStreamingAdminService"/> in your DI container.
/// </summary>
public sealed class McpAdminServiceBridge : IMcpAdminService
{
    private readonly IStreamingAdminService _admin;
    private BeepMcpServer?              _mcpServer;
    private NaturalLanguageQueryBridge? _nlBridge;

    private static readonly JsonSerializerOptions s_json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public McpAdminServiceBridge(IStreamingAdminService admin)
    {
        _admin = admin ?? throw new ArgumentNullException(nameof(admin));
    }

    /// <inheritdoc/>
    public void SetMcpServices(BeepMcpServer mcpServer, NaturalLanguageQueryBridge nlBridge)
    {
        _mcpServer = mcpServer;
        _nlBridge  = nlBridge;
    }

    // ═══════════════════════════════════════════════════════════════════
    //  MCP Server Info
    // ═══════════════════════════════════════════════════════════════════

    /// <inheritdoc/>
    public Task<OperationResult<McpServerInfoDto>> GetMcpServerInfoAsync(CancellationToken ct = default)
    {
        if (_mcpServer is null)
            return Task.FromResult(OperationResult<McpServerInfoDto>.Fail("MCP server not configured.", 501));

        var tools     = new McpToolRegistry(_admin);
        var resources = new McpResourceProvider(_admin);
        var prompts   = new McpPromptProvider(_admin);

        var dto = new McpServerInfoDto
        {
            Name            = BeepMcpServer.ServerName,
            Version         = BeepMcpServer.ServerVersion,
            ProtocolVersion = BeepMcpServer.ProtocolVersion,
            ToolCount       = tools.ListTools().Count,
            ResourceCount   = resources.ListResources().Count,
            PromptCount     = prompts.ListPrompts().Count
        };

        return Task.FromResult(OperationResult<McpServerInfoDto>.Ok(dto));
    }

    // ═══════════════════════════════════════════════════════════════════
    //  MCP Tool List
    // ═══════════════════════════════════════════════════════════════════

    /// <inheritdoc/>
    public Task<OperationResult<IReadOnlyList<McpToolSummaryDto>>> ListMcpToolsAsync(CancellationToken ct = default)
    {
        if (_mcpServer is null)
            return Task.FromResult(OperationResult<IReadOnlyList<McpToolSummaryDto>>.Fail("MCP server not configured.", 501));

        var registry = new McpToolRegistry(_admin);
        var tools    = registry.ListTools();

        IReadOnlyList<McpToolSummaryDto> dtos = tools
            .Select(t => new McpToolSummaryDto
            {
                Name               = t.Name,
                Description        = t.Description,
                RequiredParameters = t.InputSchema?.Required?.AsReadOnly()
            })
            .ToList()
            .AsReadOnly();

        return Task.FromResult(OperationResult<IReadOnlyList<McpToolSummaryDto>>.Ok(dtos));
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Natural Language Query
    // ═══════════════════════════════════════════════════════════════════

    /// <inheritdoc/>
    public async Task<OperationResult<NlQueryResultDto>> NaturalLanguageQueryAsync(
        string question, string? context = null, CancellationToken ct = default)
    {
        if (_nlBridge is null)
            return OperationResult<NlQueryResultDto>.Fail("Natural language query bridge not configured.", 501);

        if (string.IsNullOrWhiteSpace(question))
            return OperationResult<NlQueryResultDto>.Fail("Question is required.", 400);

        var result = await _nlBridge.ProcessQuestionAsync(question, context, ct).ConfigureAwait(false);

        var dto = new NlQueryResultDto
        {
            Question        = question,
            SystemPrompt    = result.Context.SystemPrompt,
            SuggestedQl     = result.SuggestedQl,
            CanAutoRun      = result.CanAutoRun,
            ExecutionResult = result.ExecutionResult,
            ExecutionError  = result.ExecutionError,
            AvailableTopics = result.Context.AvailableTopics?
                .Where(t => !t.IsInternal)
                .Select(t => new NlTopicInfoDto
                {
                    Name           = t.Name,
                    PartitionCount = t.PartitionCount,
                    MessageCount   = t.MessageCount
                })
                .ToList()
                .AsReadOnly()
        };

        return OperationResult<NlQueryResultDto>.Ok(dto);
    }
}
