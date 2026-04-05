using System;
using System.Threading.Tasks;
using NSubstitute;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Mcp;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

/// <summary>
/// Regression tests for <see cref="BeepMcpServer"/> JSON-RPC protocol behaviour:
/// initialization guard, method routing, and parse-error handling.
/// </summary>
[Trait("Category", "ExampleRegression")]
public sealed class McpAuthRegressionTest
{
    // ── Fixture ───────────────────────────────────────────────────────────────

    private static BeepMcpServer BuildServer()
    {
        var admin     = Substitute.For<IStreamingAdminService>();
        var tools     = new McpToolRegistry(admin);
        var resources = new McpResourceProvider(admin);
        var prompts   = new McpPromptProvider(admin);
        return new BeepMcpServer(tools, resources, prompts);
    }

    // ── Facts ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task MalformedJson_ReturnsParseError()
    {
        // Arrange
        var server = BuildServer();

        // Act
        var response = await server.HandleMessageAsync("{ this is not json }");

        // Assert
        Assert.NotNull(response);
        Assert.NotNull(response!.Error);
        Assert.Equal(-32700, response.Error!.Code);
    }

    [Fact]
    public async Task AnyMethod_BeforeInitialize_ReturnsInvalidParamsError()
    {
        // Arrange — fresh server, initialize NOT called
        var server = BuildServer();
        const string req = """{"jsonrpc":"2.0","id":1,"method":"tools/list","params":null}""";

        // Act
        var response = await server.HandleMessageAsync(req);

        // Assert
        Assert.NotNull(response);
        Assert.NotNull(response!.Error);
        Assert.Equal(-32602, response.Error!.Code);
    }

    [Fact]
    public async Task Initialize_ThenToolsList_ReturnsOkResult()
    {
        // Arrange
        var server = BuildServer();
        const string initReq = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""";

        // Act — initialize first
        var initResp = await server.HandleMessageAsync(initReq);
        Assert.Null(initResp?.Error);

        // Then request the tools list
        const string listReq = """{"jsonrpc":"2.0","id":2,"method":"tools/list","params":null}""";
        var listResp = await server.HandleMessageAsync(listReq);

        // Assert
        Assert.NotNull(listResp);
        Assert.Null(listResp!.Error);
        Assert.NotNull(listResp.Result);
    }

    [Fact]
    public async Task UnknownMethod_AfterInitialize_ReturnsMethodNotFound()
    {
        // Arrange
        var server = BuildServer();
        const string initReq   = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""";
        const string unknownReq = """{"jsonrpc":"2.0","id":2,"method":"widgets/frobnicate","params":null}""";

        await server.HandleMessageAsync(initReq);

        // Act
        var response = await server.HandleMessageAsync(unknownReq);

        // Assert
        Assert.NotNull(response);
        Assert.NotNull(response!.Error);
        Assert.Equal(-32601, response.Error!.Code);
    }

    [Fact]
    public async Task Ping_BeforeInitialize_IsAllowedByProtocol()
    {
        // Arrange — "ping" is whitelisted in the initialization guard
        var server = BuildServer();
        const string pingReq = """{"jsonrpc":"2.0","id":1,"method":"ping","params":null}""";

        // Act
        var response = await server.HandleMessageAsync(pingReq);

        // Assert — no error; ping is explicitly allowed before initialize
        Assert.NotNull(response);
        Assert.Null(response!.Error);
    }
}
