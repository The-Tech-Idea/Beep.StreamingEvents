using System.Collections.Generic;
using System;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Examples;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Collection("ConsoleExample")]
[Trait("Category", "ExampleRegression")]
public sealed class McpIntegrationExampleRegressionTest
{
    [Fact]
    public async Task RunAsync_CompletesWithCurrentMcpContracts()
    {
        var admin = BuildAdminService();

        await using var console = await ConsoleCaptureScope.CreateAsync();

        await McpIntegrationExample.RunAsync(admin);

        var output = console.Output;
        Assert.Contains("=== MCP Integration Example ===", output, StringComparison.Ordinal);
        Assert.Contains("Available tools:", output, StringComparison.Ordinal);
        Assert.Contains("Natural Language Query Bridge", output, StringComparison.Ordinal);
        Assert.Contains("=== MCP Integration Example Complete ===", output, StringComparison.Ordinal);
    }

    private static IStreamingAdminService BuildAdminService()
    {
        var admin = Substitute.For<IStreamingAdminService>();

        admin.GetTopicsAsync(Arg.Any<PaginationRequest>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(OperationResult<PagedResult<TopicSummaryDto>>.Ok(PagedResult<TopicSummaryDto>.Empty())));

        admin.GetTopicDetailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(OperationResult<TopicDetailDto>.NotFound("Topic not found.")));

        admin.GetCurrentMetricsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(OperationResult<IReadOnlyList<StreamMetricDto>>.Ok(Array.Empty<StreamMetricDto>())));

        admin.GetSchemasAsync(Arg.Any<PaginationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(OperationResult<PagedResult<SchemaDto>>.Ok(PagedResult<SchemaDto>.Empty())));

        admin.ListContinuousQueriesAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(OperationResult<IReadOnlyList<ContinuousQueryDto>>.Ok(Array.Empty<ContinuousQueryDto>())));

        return admin;
    }
}