// ───────────────────────────────────────────────────────────────────────
//  Beep.StreamingEvents — Phase 11 · MCP Protocol Models
//  Core JSON-RPC 2.0 and Model Context Protocol types.
// ───────────────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TheTechIdea.Beep.StreamandEvents.Mcp;

// ════════════════════════════════════════════════════════════════════════
//  JSON-RPC 2.0 Types
// ════════════════════════════════════════════════════════════════════════

public sealed class JsonRpcRequest
{
    [JsonPropertyName("jsonrpc")] public string JsonRpc { get; set; } = "2.0";
    [JsonPropertyName("id")]      public object? Id { get; set; }
    [JsonPropertyName("method")]  public string Method { get; set; } = "";
    [JsonPropertyName("params")]  public JsonElement? Params { get; set; }
}

public sealed class JsonRpcResponse
{
    [JsonPropertyName("jsonrpc")] public string JsonRpc { get; set; } = "2.0";
    [JsonPropertyName("id")]      public object? Id { get; set; }
    [JsonPropertyName("result")]  public object? Result { get; set; }
    [JsonPropertyName("error")]   public JsonRpcError? Error { get; set; }

    public static JsonRpcResponse Ok(object? id, object? result)
        => new() { Id = id, Result = result };

    public static JsonRpcResponse Err(object? id, int code, string message, object? data = null)
        => new() { Id = id, Error = new JsonRpcError { Code = code, Message = message, Data = data } };
}

public sealed class JsonRpcError
{
    [JsonPropertyName("code")]    public int Code { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = "";
    [JsonPropertyName("data")]    public object? Data { get; set; }
}

// ════════════════════════════════════════════════════════════════════════
//  MCP Protocol — Initialize
// ════════════════════════════════════════════════════════════════════════

public sealed class McpInitializeParams
{
    [JsonPropertyName("protocolVersion")] public string ProtocolVersion { get; set; } = "";
    [JsonPropertyName("capabilities")]    public McpClientCapabilities? Capabilities { get; set; }
    [JsonPropertyName("clientInfo")]      public McpImplementation? ClientInfo { get; set; }
}

public sealed class McpClientCapabilities
{
    [JsonPropertyName("roots")]    public McpRootsCapability? Roots { get; set; }
    [JsonPropertyName("sampling")] public McpSamplingCapability? Sampling { get; set; }
}

public sealed class McpRootsCapability
{
    [JsonPropertyName("listChanged")] public bool ListChanged { get; set; }
}

public sealed class McpSamplingCapability { }

public sealed class McpInitializeResult
{
    [JsonPropertyName("protocolVersion")] public string ProtocolVersion { get; set; } = "2024-11-05";

    [JsonPropertyName("capabilities")]
    public McpServerCapabilities Capabilities { get; set; } = new();

    [JsonPropertyName("serverInfo")]
    public McpImplementation ServerInfo { get; set; } = new();
}

public sealed class McpServerCapabilities
{
    [JsonPropertyName("tools")]     public McpToolsCapability? Tools { get; set; }
    [JsonPropertyName("resources")] public McpResourcesCapability? Resources { get; set; }
    [JsonPropertyName("prompts")]   public McpPromptsCapability? Prompts { get; set; }
}

public sealed class McpToolsCapability
{
    [JsonPropertyName("listChanged")] public bool ListChanged { get; set; }
}

public sealed class McpResourcesCapability
{
    [JsonPropertyName("subscribe")]   public bool Subscribe { get; set; }
    [JsonPropertyName("listChanged")] public bool ListChanged { get; set; }
}

public sealed class McpPromptsCapability
{
    [JsonPropertyName("listChanged")] public bool ListChanged { get; set; }
}

public sealed class McpImplementation
{
    [JsonPropertyName("name")]    public string Name { get; set; } = "";
    [JsonPropertyName("version")] public string Version { get; set; } = "";
}

// ════════════════════════════════════════════════════════════════════════
//  MCP Protocol — Tools
// ════════════════════════════════════════════════════════════════════════

public sealed class McpTool
{
    [JsonPropertyName("name")]        public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("inputSchema")] public McpJsonSchema InputSchema { get; set; } = new();
}

public sealed class McpJsonSchema
{
    [JsonPropertyName("type")]       public string Type { get; set; } = "object";
    [JsonPropertyName("properties")] public Dictionary<string, McpPropertySchema> Properties { get; set; } = new();
    [JsonPropertyName("required")]   public List<string>? Required { get; set; }
}

public sealed class McpPropertySchema
{
    [JsonPropertyName("type")]        public string Type { get; set; } = "string";
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("default")]     public object? Default { get; set; }
    [JsonPropertyName("enum")]        public List<string>? Enum { get; set; }
}

public sealed class McpToolCallParams
{
    [JsonPropertyName("name")]      public string Name { get; set; } = "";
    [JsonPropertyName("arguments")] public Dictionary<string, JsonElement>? Arguments { get; set; }
}

public sealed class McpToolCallResult
{
    [JsonPropertyName("content")]   public List<McpContent> Content { get; set; } = new();
    [JsonPropertyName("isError")]   public bool IsError { get; set; }
}

// ════════════════════════════════════════════════════════════════════════
//  MCP Protocol — Resources
// ════════════════════════════════════════════════════════════════════════

public sealed class McpResource
{
    [JsonPropertyName("uri")]         public string Uri { get; set; } = "";
    [JsonPropertyName("name")]        public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("mimeType")]    public string? MimeType { get; set; }
}

public sealed class McpResourceReadParams
{
    [JsonPropertyName("uri")] public string Uri { get; set; } = "";
}

public sealed class McpResourceReadResult
{
    [JsonPropertyName("contents")] public List<McpResourceContent> Contents { get; set; } = new();
}

public sealed class McpResourceContent
{
    [JsonPropertyName("uri")]      public string Uri { get; set; } = "";
    [JsonPropertyName("mimeType")] public string? MimeType { get; set; }
    [JsonPropertyName("text")]     public string? Text { get; set; }
}

// ════════════════════════════════════════════════════════════════════════
//  MCP Protocol — Prompts
// ════════════════════════════════════════════════════════════════════════

public sealed class McpPrompt
{
    [JsonPropertyName("name")]        public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("arguments")]   public List<McpPromptArgument>? Arguments { get; set; }
}

public sealed class McpPromptArgument
{
    [JsonPropertyName("name")]        public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("required")]    public bool Required { get; set; }
}

public sealed class McpPromptGetParams
{
    [JsonPropertyName("name")]      public string Name { get; set; } = "";
    [JsonPropertyName("arguments")] public Dictionary<string, string>? Arguments { get; set; }
}

public sealed class McpPromptGetResult
{
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("messages")]    public List<McpPromptMessage> Messages { get; set; } = new();
}

public sealed class McpPromptMessage
{
    [JsonPropertyName("role")]    public string Role { get; set; } = "user";
    [JsonPropertyName("content")] public McpContent Content { get; set; } = new();
}

// ════════════════════════════════════════════════════════════════════════
//  MCP Protocol — Shared Content Type
// ════════════════════════════════════════════════════════════════════════

public sealed class McpContent
{
    [JsonPropertyName("type")]     public string Type { get; set; } = "text";
    [JsonPropertyName("text")]     public string? Text { get; set; }
    [JsonPropertyName("mimeType")] public string? MimeType { get; set; }

    public static McpContent TextContent(string text)
        => new() { Type = "text", Text = text };

    public static McpContent JsonContent(string json)
        => new() { Type = "text", Text = json, MimeType = "application/json" };
}

// ════════════════════════════════════════════════════════════════════════
//  MCP Protocol — List Results
// ════════════════════════════════════════════════════════════════════════

public sealed class McpToolListResult
{
    [JsonPropertyName("tools")] public List<McpTool> Tools { get; set; } = new();
}

public sealed class McpResourceListResult
{
    [JsonPropertyName("resources")] public List<McpResource> Resources { get; set; } = new();
}

public sealed class McpPromptListResult
{
    [JsonPropertyName("prompts")] public List<McpPrompt> Prompts { get; set; } = new();
}
