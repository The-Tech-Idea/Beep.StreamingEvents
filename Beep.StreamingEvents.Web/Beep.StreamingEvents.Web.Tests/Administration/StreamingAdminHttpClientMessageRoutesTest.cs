using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Beep.StreamingEvents.Web.Web.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Administration;

public sealed class StreamingAdminHttpClientMessageRoutesTest
{
    [Fact]
    public async Task GetMessagesAsync_UsesV1RouteAndEncodesAllSupportedFilters()
    {
        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(PagedResult<MessageDto>.Empty(page: 1, pageSize: 25)));
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var from = new DateTimeOffset(2026, 4, 12, 10, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 4, 12, 12, 30, 0, TimeSpan.Zero);

        var response = await client.GetMessagesAsync(
            "orders/eu",
            new MessageFilterViewModel
            {
                PageSize = 25,
                FromOffset = 42,
                FromTimestamp = from,
                ToTimestamp = to,
                KeyFilter = "order-1",
                ValueFilter = "created",
                HeaderFilter = "trace-123",
            });

        var expectedFrom = Uri.EscapeDataString(from.ToString("O", CultureInfo.InvariantCulture));
        var expectedTo = Uri.EscapeDataString(to.ToString("O", CultureInfo.InvariantCulture));

        Assert.True(response.IsSuccess);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(
            $"/api/v1/messages/orders%2Feu?pageSize=25&fromOffset=42&fromTimestamp={expectedFrom}&toTimestamp={expectedTo}&keyFilter=order-1&valueFilter=created&headerFilter=trace-123",
            handler.LastRequest!.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task ProduceMessageAsync_PostsToV1MessagesRoute()
    {
        using var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Accepted)
        {
            Content = new ByteArrayContent([])
        });
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.ProduceMessageAsync(new ProduceMessageViewModel
        {
            Topic = "orders",
            Key = "order-1",
            Value = "{\"status\":\"created\"}",
            ValueEncoding = "json",
        });

        Assert.True(response.IsSuccess);
        Assert.True(response.Value);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal("/api/v1/messages", handler.LastRequest.RequestUri!.PathAndQuery);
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