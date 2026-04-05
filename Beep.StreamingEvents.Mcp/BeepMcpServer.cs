// ───────────────────────────────────────────────────────────────────────
//  Beep.StreamingEvents — Phase 11 · MCP Server
//  JSON-RPC 2.0 based Model Context Protocol server.
//  Supports stdio and HTTP/SSE transports.
// ───────────────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Mcp;

/// <summary>
/// Model Context Protocol server — handles JSON-RPC 2.0 messages and delegates to
/// <see cref="McpToolRegistry"/>, <see cref="McpResourceProvider"/>, and <see cref="McpPromptProvider"/>.
/// </summary>
public sealed class BeepMcpServer : IAsyncDisposable
{
    public const string ProtocolVersion = "2024-11-05";
    public const string ServerName      = "beep-streaming";
    public const string ServerVersion   = "1.0.0";

    private readonly McpToolRegistry      _tools;
    private readonly McpResourceProvider  _resources;
    private readonly McpPromptProvider    _prompts;
    private readonly ILogger<BeepMcpServer>? _logger;
    private bool _initialized;

    private static readonly JsonSerializerOptions s_json = new()
    {
        PropertyNamingPolicy        = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition      = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Creates the server with fully-injected subsystems (preferred — DI-friendly).
    /// Register <see cref="McpToolRegistry"/>, <see cref="McpResourceProvider"/>, and
    /// <see cref="McpPromptProvider"/> as singletons in your DI container and inject them here.
    /// </summary>
    public BeepMcpServer(
        McpToolRegistry      tools,
        McpResourceProvider  resources,
        McpPromptProvider    prompts,
        ILogger<BeepMcpServer>? logger = null)
    {
        _tools     = tools     ?? throw new ArgumentNullException(nameof(tools));
        _resources = resources ?? throw new ArgumentNullException(nameof(resources));
        _prompts   = prompts   ?? throw new ArgumentNullException(nameof(prompts));
        _logger    = logger;
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Core Message Handler
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// Processes a single JSON-RPC request and returns a response.
    /// Returns null for notifications (no id).
    /// </summary>
    public async Task<JsonRpcResponse?> HandleMessageAsync(
        string rawJson, CancellationToken ct = default)
    {
        JsonRpcRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<JsonRpcRequest>(rawJson, s_json);
        }
        catch (JsonException ex)
        {
            _logger?.LogWarning(ex, "Failed to parse JSON-RPC request.");
            return JsonRpcResponse.Err(null, -32700, "Parse error");
        }

        if (request is null)
            return JsonRpcResponse.Err(null, -32600, "Invalid request");

        // Notifications have no id — no response expected
        var isNotification = request.Id is null;

        _logger?.LogDebug("MCP ← {Method} (id={Id})", request.Method, request.Id);

        try
        {
            var result = await DispatchAsync(request, ct).ConfigureAwait(false);
            return isNotification ? null : JsonRpcResponse.Ok(request.Id, result);
        }
        catch (McpMethodNotFoundException)
        {
            return isNotification ? null : JsonRpcResponse.Err(request.Id, -32601, $"Method not found: {request.Method}");
        }
        catch (McpInvalidParamsException ex)
        {
            return isNotification ? null : JsonRpcResponse.Err(request.Id, -32602, ex.Message);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "MCP handler error for {Method}", request.Method);
            return isNotification ? null : JsonRpcResponse.Err(request.Id, -32603, $"Internal error: {ex.Message}");
        }
    }

    /// <summary>
    /// Serializes a response to JSON.
    /// </summary>
    public static string Serialize(JsonRpcResponse response)
        => JsonSerializer.Serialize(response, s_json);

    // ═══════════════════════════════════════════════════════════════════
    //  Method Dispatcher
    // ═══════════════════════════════════════════════════════════════════

    private async Task<object?> DispatchAsync(JsonRpcRequest request, CancellationToken ct)
    {
        // AR-4 (P7-05): guard all methods except the handshake trio behind initialization check.
        if (!_initialized &&
            request.Method is not ("initialize" or "initialized" or "ping"))
        {
            throw new McpInvalidParamsException("Session not initialized. Call 'initialize' first.");
        }

        return request.Method switch
        {
            "initialize"     => HandleInitialize(request),
            "initialized"    => null, // notification, no result
            "ping"           => new { },
            "tools/list"     => HandleToolsList(),
            "tools/call"     => await HandleToolsCallAsync(request, ct).ConfigureAwait(false),
            "resources/list" => HandleResourcesList(),
            "resources/read" => await HandleResourcesReadAsync(request, ct).ConfigureAwait(false),
            "prompts/list"   => HandlePromptsList(),
            "prompts/get"    => await HandlePromptsGetAsync(request, ct).ConfigureAwait(false),
            _                => throw new McpMethodNotFoundException()
        };
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Handler Implementations
    // ═══════════════════════════════════════════════════════════════════

    private McpInitializeResult HandleInitialize(JsonRpcRequest request)
    {
        _initialized = true;
        _logger?.LogInformation("MCP session initialized.");

        return new McpInitializeResult
        {
            ProtocolVersion = ProtocolVersion,
            Capabilities = new McpServerCapabilities
            {
                Tools     = new McpToolsCapability { ListChanged = false },
                Resources = new McpResourcesCapability { Subscribe = false, ListChanged = false },
                Prompts   = new McpPromptsCapability { ListChanged = false }
            },
            ServerInfo = new McpImplementation
            {
                Name    = ServerName,
                Version = ServerVersion
            }
        };
    }

    private McpToolListResult HandleToolsList()
        => new() { Tools = new List<McpTool>(_tools.ListTools()) };

    private async Task<McpToolCallResult> HandleToolsCallAsync(JsonRpcRequest request, CancellationToken ct)
    {
        var callParams = DeserializeParams<McpToolCallParams>(request);
        if (string.IsNullOrWhiteSpace(callParams.Name))
            throw new McpInvalidParamsException("Tool name is required.");

        return await _tools.InvokeAsync(callParams.Name, callParams.Arguments, ct).ConfigureAwait(false);
    }

    private McpResourceListResult HandleResourcesList()
        => new() { Resources = new List<McpResource>(_resources.ListResources()) };

    private async Task<McpResourceReadResult> HandleResourcesReadAsync(JsonRpcRequest request, CancellationToken ct)
    {
        var readParams = DeserializeParams<McpResourceReadParams>(request);
        if (string.IsNullOrWhiteSpace(readParams.Uri))
            throw new McpInvalidParamsException("Resource URI is required.");

        return await _resources.ReadAsync(readParams.Uri, ct).ConfigureAwait(false);
    }

    private McpPromptListResult HandlePromptsList()
        => new() { Prompts = new List<McpPrompt>(_prompts.ListPrompts()) };

    private async Task<McpPromptGetResult> HandlePromptsGetAsync(JsonRpcRequest request, CancellationToken ct)
    {
        var getParams = DeserializeParams<McpPromptGetParams>(request);
        if (string.IsNullOrWhiteSpace(getParams.Name))
            throw new McpInvalidParamsException("Prompt name is required.");

        return await _prompts.GetPromptAsync(getParams.Name, getParams.Arguments, ct).ConfigureAwait(false);
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Stdio Transport Loop
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// Runs the MCP server over stdio (stdin → requests, stdout → responses).
    /// This is the standard transport for VS Code Copilot and Claude Desktop.
    /// </summary>
    public async Task RunStdioAsync(CancellationToken ct = default)
    {
        _logger?.LogInformation("BeepMCP server starting on stdio transport …");

        using var reader = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        using var writer = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false))
        {
            AutoFlush = true
        };

        while (!ct.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
            if (line is null) break; // EOF — client disconnected

            if (string.IsNullOrWhiteSpace(line)) continue;

            var response = await HandleMessageAsync(line, ct).ConfigureAwait(false);
            if (response is not null)
            {
                var json = Serialize(response);
                await writer.WriteLineAsync(json.AsMemory(), ct).ConfigureAwait(false);
            }
        }

        _logger?.LogInformation("BeepMCP server stdio transport stopped.");
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Helper for deserialization
    // ═══════════════════════════════════════════════════════════════════

    private static T DeserializeParams<T>(JsonRpcRequest request) where T : new()
    {
        if (request.Params is null || request.Params.Value.ValueKind == JsonValueKind.Undefined)
            return new T();
        return request.Params.Value.Deserialize<T>(s_json) ?? new T();
    }

    // ═══════════════════════════════════════════════════════════════════
    //  Dispose
    // ═══════════════════════════════════════════════════════════════════

    public ValueTask DisposeAsync()
    {
        _logger?.LogDebug("BeepMcpServer disposed.");
        return default;
    }
}

// ════════════════════════════════════════════════════════════════════════
//  Internal Exceptions for method dispatch
// ════════════════════════════════════════════════════════════════════════

internal sealed class McpMethodNotFoundException : Exception
{
    public McpMethodNotFoundException() : base("Method not found.") { }
}

internal sealed class McpInvalidParamsException : Exception
{
    public McpInvalidParamsException(string message) : base(message) { }
}
