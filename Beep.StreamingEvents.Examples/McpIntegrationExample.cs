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
using System.Linq;
using System.Threading;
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
            await using var mcpServer = new BeepMcpServer(adminService);
            Console.WriteLine($"  Protocol: {BeepMcpServer.ProtocolVersion}");
            Console.WriteLine($"  Server:   {BeepMcpServer.ServerName} v{BeepMcpServer.ServerVersion}\n");

            // ── 2. Handle initialize request ──────────────────────────────────
            Console.WriteLine("--- Initialize Handshake ---");
            var initRequest = BeepMcpServer.Serialize(new JsonRpcRequest
            {
                JsonRpc = "2.0",
                Id = "1",
                Method = "initialize",
                Params = new McpInitializeParams
                {
                    ProtocolVersion = BeepMcpServer.ProtocolVersion,
                    ClientInfo = new McpImplementation { Name = "demo-client", Version = "1.0" },
                    Capabilities = new McpClientCapabilities()
                }
            });

            var initResponse = await mcpServer.HandleMessageAsync(initRequest);
            if (initResponse != null)
            {
                Console.WriteLine($"  Response ID: {initResponse.Id}");
                Console.WriteLine($"  Has result: {initResponse.Result != null}");
                Console.WriteLine($"  Has error:  {initResponse.Error != null}\n");
            }

            // ── 3. Tool registry ──────────────────────────────────────────────
            Console.WriteLine("--- Tool Registry ---");
            var toolRegistry = new McpToolRegistry(adminService);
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
            var toolCallRequest = BeepMcpServer.Serialize(new JsonRpcRequest
            {
                JsonRpc = "2.0",
                Id = "2",
                Method = "tools/call",
                Params = new McpToolCallParams
                {
                    Name = "list_topics",
                    Arguments = new System.Collections.Generic.Dictionary<string, object>()
                }
            });

            var toolResponse = await mcpServer.HandleMessageAsync(toolCallRequest);
            Console.WriteLine($"  Tool call response: {toolResponse?.Error == null}\n");

            // ── 4. Resource provider ──────────────────────────────────────────
            Console.WriteLine("--- Resource Provider ---");
            var resourceProvider = new McpResourceProvider(adminService);
            var resources = resourceProvider.ListResources();

            Console.WriteLine($"  Available resources: {resources.Count}");
            foreach (var res in resources.Take(5))
            {
                Console.WriteLine($"    {res.Uri}: {res.Name}");
            }
            Console.WriteLine();

            // ── 5. Prompt provider ────────────────────────────────────────────
            Console.WriteLine("--- Prompt Provider ---");
            var promptProvider = new McpPromptProvider(adminService);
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
                    new System.Collections.Generic.Dictionary<string, string>());
                Console.WriteLine($"  Prompt '{firstPrompt.Name}': {promptResult.Messages?.Count ?? 0} messages\n");
            }

            // ── 6. Natural language query bridge ──────────────────────────────
            Console.WriteLine("--- Natural Language Query Bridge ---");
            var nlBridge = new NaturalLanguageQueryBridge(adminService);

            // Build query context
            var context = await nlBridge.BuildQueryContextAsync();
            Console.WriteLine($"  Query context built (topics, schemas, examples available)\n");

            // Process a natural language question
            var nlResult = await nlBridge.ProcessQuestionAsync(
                "Show me all orders with total greater than 100");
            Console.WriteLine($"  NL Question: 'Show me all orders with total > 100'");
            Console.WriteLine($"  Generated query: {nlResult.Query ?? "(none)"}");
            Console.WriteLine($"  Confidence: {nlResult.Confidence ?? "(unknown)"}");
            Console.WriteLine($"  Explanation: {nlResult.Explanation ?? "(none)"}\n");

            Console.WriteLine("=== MCP Integration Example Complete ===");
        }
    }
}
