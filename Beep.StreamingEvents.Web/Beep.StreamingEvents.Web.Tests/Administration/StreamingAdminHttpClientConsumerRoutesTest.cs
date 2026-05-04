using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Beep.StreamingEvents.Web.Web.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Administration;

public sealed class StreamingAdminHttpClientConsumerRoutesTest
{
    [Fact]
    public async Task GetConsumerGroupsAsync_UsesV1RouteAndEncodesFilters()
    {
        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(PagedResult<ConsumerGroupSummaryDto>.Empty(page: 1, pageSize: 25)));
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.GetConsumerGroupsAsync(page: 2, pageSize: 50, search: "orders/eu", stateFilter: "Rebalancing");

        Assert.True(response.IsSuccess);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(
            "/api/v1/consumers?page=2&pageSize=50&search=orders%2Feu&stateFilter=Rebalancing",
            handler.LastRequest!.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task ResetOffsetAsync_PostsResetRouteAndBackfillsGroupId()
    {
        using var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NoContent)
        {
            Content = new ByteArrayContent([])
        });
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.ResetOffsetAsync("group-a", new ResetOffsetViewModel
        {
            Topic = "orders",
            Target = "SpecificOffset",
            Offset = 42,
        });

        Assert.True(response.IsSuccess);
        Assert.True(response.Value);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal("/api/v1/consumers/reset-offset", handler.LastRequest.RequestUri!.PathAndQuery);

        using var json = JsonDocument.Parse(await handler.LastRequest.Content!.ReadAsStringAsync());
        Assert.Equal("group-a", json.RootElement.GetProperty("groupId").GetString());
        Assert.Equal("orders", json.RootElement.GetProperty("topic").GetString());
        Assert.Equal(42, json.RootElement.GetProperty("offset").GetInt64());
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