using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Beep.StreamingEvents.Web.Contracts.Runtime;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Administration;

public sealed class NodeRuntimeProfileHttpClientTest
{
    [Fact]
    public async Task GetProfileAsync_AppendsConfigPathQuery()
    {
        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(new NodeRuntimeProfileActionResponse(
            true,
            false,
            "Loaded runtime profile.",
            null,
            "None",
            Array.Empty<string>(),
            Array.Empty<OperatorValidationIssue>(),
            new NodeRuntimeProfileSnapshot(
                "api-node-1",
                "Local ApiService Node",
                "Broker",
                "memory",
                null,
                false,
                Array.Empty<string>(),
                1,
                true,
                9091,
                true,
                @"C:\runtime\beepstream.json",
                null,
                false,
                new[] { @"C:\runtime\beepstream.json" }))));

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new NodeRuntimeProfileHttpClient(httpClient);
        var response = await client.GetProfileAsync(@"C:\runtime\beepstream.json");

        Assert.True(response.IsSuccess);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Get, handler.LastRequest!.Method);
        Assert.Equal(
            "/api/v1/node-config?configPath=C%3A%5Cruntime%5Cbeepstream.json",
            handler.LastRequest.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task SaveProfileAsync_RoundTripsValidationPayloadOnFailure()
    {
        var validationIssues = new[]
        {
            new OperatorValidationIssue("NodeId", "Node ID is required.")
        };

        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(
            new NodeRuntimeProfileActionResponse(
                false,
                false,
                "Runtime profile request is invalid.",
                "Review the validation issues and try again.",
                "Validation",
                Array.Empty<string>(),
                validationIssues,
                null),
            HttpStatusCode.BadRequest));

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new NodeRuntimeProfileHttpClient(httpClient);
        var response = await client.SaveProfileAsync(new NodeRuntimeProfileApplyRequest(
            string.Empty,
            null,
            "Broker",
            "memory",
            null,
            false,
            Array.Empty<string>(),
            1,
            true,
            9091,
            true,
            @"C:\runtime\beepstream.json"));

        Assert.False(response.IsSuccess);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal("/api/v1/node-config", handler.LastRequest.RequestUri!.PathAndQuery);
        Assert.Single(response.ValidationIssues);
        Assert.Equal("NodeId", response.ValidationIssues[0].Field);
        Assert.Equal("Node ID is required.", response.ValidationIssues[0].Message);
    }

    private static HttpResponseMessage CreateJsonResponse<T>(T payload, HttpStatusCode statusCode = HttpStatusCode.OK)
        => new(statusCode)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(payload),
                Encoding.UTF8,
                "application/json")
        };

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
            => _handler = handler;

        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(_handler(request));
        }
    }
}