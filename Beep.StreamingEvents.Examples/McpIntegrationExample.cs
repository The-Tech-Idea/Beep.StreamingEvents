// ============================================================================
// Example: MCP Integration — Model Context Protocol Server & NL Queries
// ============================================================================
// Demonstrates the BeepMcpServer (JSON-RPC 2.0), McpToolRegistry for tool
// discovery, McpResourceProvider for streaming resources, McpPromptProvider
// for pre-built prompts, and NaturalLanguageQueryBridge for NL→BeepQL.
//
// Key classes: BeepMcpServer, McpToolRegistry, McpResourceProvider,
//              McpPromptProvider, NaturalLanguageQueryBridge
//
// Config file: mcp.properties
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Mcp;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class McpIntegrationExample
    {
        public static async Task RunAsync(IStreamingAdminService adminService)
        {
            Console.WriteLine("=== MCP Integration Example ===\n");

            // ── 1. Create MCP server ──────────────────────────────────────────
            Console.WriteLine("--- BeepMcpServer ---");
            var toolRegistry = new McpToolRegistry(adminService);
            var resourceProvider = new McpResourceProvider(adminService);
            var promptProvider = new McpPromptProvider(adminService);
            await using var mcpServer = new BeepMcpServer(toolRegistry, resourceProvider, promptProvider);
            Console.WriteLine($"  Protocol: {BeepMcpServer.ProtocolVersion}");
            Console.WriteLine($"  Server:   {BeepMcpServer.ServerName} v{BeepMcpServer.ServerVersion}\n");

            // ── 2. Handle initialize request ──────────────────────────────────
            Console.WriteLine("--- Initialize Handshake ---");
            var initRequest = SerializeRequest(new JsonRpcRequest
            {
                JsonRpc = "2.0",
                Id = "1",
                Method = "initialize",
                Params = ToJsonElement(new McpInitializeParams
                {
                    ProtocolVersion = BeepMcpServer.ProtocolVersion,
                    ClientInfo = new McpImplementation { Name = "demo-client", Version = "1.0" },
                    Capabilities = new McpClientCapabilities()
                })
            });

            var initResponse = await mcpServer.HandleMessageAsync(initRequest);
            if (initResponse?.Result is McpInitializeResult initResult)
            {
                Console.WriteLine($"  Response ID: {initResponse.Id}");
                Console.WriteLine($"  Protocol:    {initResult.ProtocolVersion}");
                Console.WriteLine($"  ServerInfo:  {initResult.ServerInfo.Name} v{initResult.ServerInfo.Version}");
                Console.WriteLine($"  Tools ready: {initResult.Capabilities.Tools is not null}\n");
            }

            // ── 3. Tool registry ──────────────────────────────────────────────
            Console.WriteLine("--- Tool Registry ---");
            var tools = toolRegistry.ListTools();

            Console.WriteLine($"  Available tools: {tools.Count}");
            foreach (var tool in tools.Take(6))
            {
                Console.WriteLine($"    {tool.Name}: {tool.Description}");
            }
            if (tools.Count > 6)
                Console.WriteLine($"    ... and {tools.Count - 6} more tools");
            Console.WriteLine();

            // Check for specific tool
            Console.WriteLine($"  Has 'list_topics': {toolRegistry.HasTool("list_topics")}");
            Console.WriteLine($"  Has 'publish_message': {toolRegistry.HasTool("publish_message")}\n");

            // Invoke a tool via JSON-RPC
            Console.WriteLine("--- Invoke Tool ---");
            var toolCallRequest = SerializeRequest(new JsonRpcRequest
            {
                JsonRpc = "2.0",
                Id = "2",
                Method = "tools/call",
                Params = ToJsonElement(new McpToolCallParams
                {
                    Name = "list_topics",
                    Arguments = new Dictionary<string, JsonElement>()
                })
            });

            var toolResponse = await mcpServer.HandleMessageAsync(toolCallRequest);
            if (toolResponse?.Result is McpToolCallResult toolCallResult)
            {
                Console.WriteLine($"  Tool call response: {!toolCallResult.IsError}");
                Console.WriteLine($"  Content items:      {toolCallResult.Content.Count}\n");
            }
            else
            {
                Console.WriteLine($"  Tool call response: {toolResponse?.Error == null}\n");
            }

            // ── 4. Resource provider ──────────────────────────────────────────
            Console.WriteLine("--- Resource Provider ---");
            var resources = resourceProvider.ListResources();

            Console.WriteLine($"  Available resources: {resources.Count}");
            foreach (var res in resources.Take(5))
            {
                Console.WriteLine($"    {res.Uri}: {res.Name}");
            }
            if (resources.Count > 0)
            {
                var firstResource = await resourceProvider.ReadAsync(resources[0].Uri);
                Console.WriteLine($"  Read '{resources[0].Name}': {firstResource.Contents.Count} content item(s)");
            }
            Console.WriteLine();

            // ── 5. Prompt provider ────────────────────────────────────────────
            Console.WriteLine("--- Prompt Provider ---");
            var prompts = promptProvider.ListPrompts();

            Console.WriteLine($"  Available prompts: {prompts.Count}");
            foreach (var prompt in prompts)
            {
                Console.WriteLine($"    {prompt.Name}: {prompt.Description}");
                if (prompt.Arguments?.Count > 0)
                {
                    foreach (var arg in prompt.Arguments)
                        Console.WriteLine($"      arg: {arg.Name} (required={arg.Required})");
                }
            }
            Console.WriteLine();

            // Get a prompt
            if (prompts.Count > 0)
            {
                var firstPrompt = prompts[0];
                var promptResult = await promptProvider.GetPromptAsync(
                    firstPrompt.Name,
                    new Dictionary<string, string>());
                Console.WriteLine($"  Prompt '{firstPrompt.Name}': {promptResult.Messages?.Count ?? 0} messages\n");
            }

            // ── 6. Natural language query bridge ──────────────────────────────
            Console.WriteLine("--- Natural Language Query Bridge ---");
            var nlBridge = new NaturalLanguageQueryBridge(adminService);
            const string seedQuestion = "Show me all messages from orders";

            // Build query context
            var context = await nlBridge.BuildQueryContextAsync(seedQuestion);
            Console.WriteLine($"  Topics available:     {context.AvailableTopics?.Count ?? 0}");
            Console.WriteLine($"  Schemas available:    {context.AvailableSchemas?.Count ?? 0}");
            Console.WriteLine($"  Continuous queries:   {context.ActiveContinuousQueries?.Count ?? 0}\n");

            // Process a natural language question
            var sampleTopic = context.AvailableTopics?.FirstOrDefault(t => !t.IsInternal)?.Name;
            var question = !string.IsNullOrWhiteSpace(sampleTopic)
                ? $"Show me all messages from {sampleTopic}"
                : seedQuestion;
            var nlResult = await nlBridge.ProcessQuestionAsync(question);
            Console.WriteLine($"  NL Question: '{question}'");
            Console.WriteLine($"  Suggested query: {nlResult.SuggestedQl ?? "(none)"}");
            Console.WriteLine($"  Auto-run possible: {nlResult.CanAutoRun}");
            Console.WriteLine($"  Execution result available: {nlResult.ExecutionResult is not null}");
            Console.WriteLine($"  Execution error: {nlResult.ExecutionError ?? "(none)"}\n");

            Console.WriteLine("=== MCP Integration Example Complete ===");
        }

        private static string SerializeRequest(JsonRpcRequest request)
            => JsonSerializer.Serialize(request);

        private static JsonElement ToJsonElement<T>(T value)
        {
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(value));
            return doc.RootElement.Clone();
        }
    }
}
