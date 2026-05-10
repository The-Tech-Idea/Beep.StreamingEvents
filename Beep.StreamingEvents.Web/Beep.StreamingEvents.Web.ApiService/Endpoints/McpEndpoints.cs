using Beep.StreamingEvents.Web.Contracts.Constants;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Mcp;
using TheTechIdea.Beep.StreamandEvents.Mcp.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

/// <summary>
/// Maps MCP HTTP endpoints (tools, resources, prompts, JSON-RPC).
/// </summary>
/// <remarks>
/// <para><b>P7-05 G-3 – No authorization:</b> The MCP route group does not call
/// <c>RequireAuthorization()</c>.  All endpoints are accessible to any caller that
/// can reach the HTTP server.</para>
/// <para><b>P7-05 G-5 – Per-request instances:</b> <c>/tools/call</c> and <c>/message</c>
/// create a new <see cref="McpToolRegistry"/> (and <see cref="BeepMcpServer"/>) per HTTP
/// request.  Tool registrations are not shared across requests.</para>
/// <para><b>P7-05 G-8 – No rate limiting:</b> The MCP HTTP endpoints do not apply request
/// throttling.  Use ASP.NET Core rate-limiting middleware or an API gateway in production.</para>
/// </remarks>
public static class McpEndpoints
{
    public static IEndpointRouteBuilder MapMcpEndpoints(this IEndpointRouteBuilder app)
    {
        var mcp = app.MapGroup(ApiRouteConstants.Mcp)
            .WithTags("MCP – AI Integration");

        // ── Server info ─────────────────────────────────────────────────────

        mcp.MapGet("/info", async ([FromServices] IMcpAdminService mcpService, CancellationToken ct) =>
        {
            var result = await mcpService.GetMcpServerInfoAsync(ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetMcpServerInfo")
        .WithSummary("Get MCP server metadata (name, version, capabilities)");

        // ── List tools ──────────────────────────────────────────────────────

        mcp.MapGet("/tools", async ([FromServices] IMcpAdminService mcpService, CancellationToken ct) =>
        {
            var result = await mcpService.ListMcpToolsAsync(ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ListMcpTools")
        .WithSummary("List all MCP tools available to AI agents");

        // ── Call tool ───────────────────────────────────────────────────────

        mcp.MapPost("/tools/call", async (McpToolCallRequest request, [FromServices] IStreamingAdminService service, CancellationToken ct) =>
        {
            var registry = new McpToolRegistry(service);
            var callResult = await registry.InvokeAsync(request.Name, request.Arguments, ct).ConfigureAwait(false);
            return Results.Ok(callResult);
        })
        .WithName("CallMcpTool")
        .WithSummary("Invoke an MCP tool by name with arguments");

        // ── List resources ──────────────────────────────────────────────────

        mcp.MapGet("/resources", async ([FromServices] IStreamingAdminService service, CancellationToken ct) =>
        {
            var provider = new McpResourceProvider(service);
            var resources = provider.ListResources();
            return Results.Ok(resources);
        })
        .WithName("ListMcpResources")
        .WithSummary("List all MCP resources (data contexts for AI agents)");

        // ── Read resource ───────────────────────────────────────────────────

        mcp.MapPost("/resources/read", async (McpResourceReadRequest request, [FromServices] IStreamingAdminService service, CancellationToken ct) =>
        {
            var provider = new McpResourceProvider(service);
            var readResult = await provider.ReadAsync(request.Uri, ct).ConfigureAwait(false);
            return Results.Ok(readResult);
        })
        .WithName("ReadMcpResource")
        .WithSummary("Read an MCP resource by URI");

        // ── List prompts ────────────────────────────────────────────────────

        mcp.MapGet("/prompts", async ([FromServices] IStreamingAdminService service, CancellationToken ct) =>
        {
            var provider = new McpPromptProvider(service);
            var prompts = provider.ListPrompts();
            return Results.Ok(prompts);
        })
        .WithName("ListMcpPrompts")
        .WithSummary("List all MCP prompt templates for AI agents");

        // ── Get prompt ──────────────────────────────────────────────────────

        mcp.MapPost("/prompts/get", async (McpPromptGetRequest request, [FromServices] IStreamingAdminService service, CancellationToken ct) =>
        {
            var provider = new McpPromptProvider(service);
            var promptResult = await provider.GetPromptAsync(request.Name, request.Arguments, ct).ConfigureAwait(false);
            return Results.Ok(promptResult);
        })
        .WithName("GetMcpPrompt")
        .WithSummary("Retrieve a populated MCP prompt by name");

        // ── Natural language query ──────────────────────────────────────────

        mcp.MapPost("/nl-query", async (NlQueryViewModel vm, [FromServices] IMcpAdminService mcpService, CancellationToken ct) =>
        {
            var result = await mcpService.NaturalLanguageQueryAsync(vm.Question, vm.Context, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("NaturalLanguageQuery")
        .WithSummary("Translate a natural language question into BeepQL with optional auto-execution");

        // ── JSON-RPC endpoint (full MCP protocol) ───────────────────────────

        mcp.MapPost("/message", async (HttpContext context, [FromServices] IStreamingAdminService service, CancellationToken ct) =>
        {
            using var reader = new StreamReader(context.Request.Body);
            var raw = await reader.ReadToEndAsync(ct).ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(raw))
                return Results.BadRequest("Empty JSON-RPC message.");

            var server = new BeepMcpServer(
                new McpToolRegistry(service),
                new McpResourceProvider(service),
                new McpPromptProvider(service));
            var response = await server.HandleMessageAsync(raw, ct).ConfigureAwait(false);

            return response is not null
                ? Results.Json(response, statusCode: 200)
                : Results.NoContent();
        })
        .WithName("McpJsonRpc")
        .WithSummary("Full MCP JSON-RPC 2.0 endpoint for AI agent communication");

        return mcp;
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Request DTOs (used only by HTTP endpoints, not by MCP protocol)
    // ═══════════════════════════════════════════════════════════════════════

    public sealed record McpToolCallRequest(string Name, Dictionary<string, JsonElement>? Arguments);
    public sealed record McpResourceReadRequest(string Uri);
    public sealed record McpPromptGetRequest(string Name, Dictionary<string, string>? Arguments);
}
