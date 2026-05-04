using System.Net;
using System.Net.Http;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Beep.StreamingEvents.Web.Web.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Administration;

public sealed class StreamingAdminHttpClientSecurityRoutesTest
{
    [Fact]
    public async Task GetAuditLogsAsync_EncodesResourceFilter_InQueryString()
    {
        var timestamp = new DateTimeOffset(2026, 4, 11, 13, 5, 0, TimeSpan.Zero);
        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse<IReadOnlyList<AuditLogEntryDto>>(
            new[]
            {
                new AuditLogEntryDto
                {
                    EntryId = "audit-1",
                    Timestamp = timestamp,
                    Principal = "admin@example.com",
                    Action = "restart-node",
                    Resource = "node-1",
                    Result = "Ok",
                }
            }));

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.GetAuditLogsAsync(new AuditLogFilter { Resource = "node-1" }, 1, 10);

        Assert.True(response.IsSuccess);
        var entry = Assert.Single(response.Value!);
        Assert.Equal("node-1", entry.Resource);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Get, handler.LastRequest!.Method);
        Assert.Equal("/api/v1/security/audit?page=1&pageSize=10&resource=node-1", handler.LastRequest.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task GetAuditLogsAsync_EncodesAllSupportedFilters_InQueryString()
    {
        var from = new DateTimeOffset(2026, 4, 11, 13, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 4, 11, 14, 0, 0, TimeSpan.Zero);
        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse<IReadOnlyList<AuditLogEntryDto>>([]));

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.GetAuditLogsAsync(
            new AuditLogFilter
            {
                Principal = "admin@example.com",
                Action = "restart node",
                Resource = "node/1",
                Result = "Ok",
                From = from,
                To = to,
            },
            2,
            25);
        var expectedFrom = Uri.EscapeDataString(from.ToString("O", CultureInfo.InvariantCulture));
        var expectedTo = Uri.EscapeDataString(to.ToString("O", CultureInfo.InvariantCulture));

        Assert.True(response.IsSuccess);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(
            $"/api/v1/security/audit?page=2&pageSize=25&principal=admin%40example.com&action=restart%20node&resource=node%2F1&result=Ok&from={expectedFrom}&to={expectedTo}",
            handler.LastRequest!.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task GetAuditLogTotalCountAsync_EncodesFilters_InQueryString()
    {
        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(12));

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.GetAuditLogTotalCountAsync(new AuditLogFilter
        {
            Resource = "node-1",
            Result = "Denied",
        });

        Assert.True(response.IsSuccess);
        Assert.Equal(12, response.Value);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(
            "/api/v1/security/audit/count?resource=node-1&result=Denied",
            handler.LastRequest!.RequestUri!.PathAndQuery);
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