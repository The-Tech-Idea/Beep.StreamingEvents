using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Beep.StreamingEvents.Web.Web.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Administration;

public sealed class StreamingAdminHttpClientMetricsRoutesTest
{
    [Fact]
    public async Task GetClusterSummaryAsync_RequestsClusterRoute_AndParsesPayload()
    {
        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(new ClusterSummaryDto
        {
            ClusterId = "cluster-a",
            NodeCount = 3,
            LeaderNodeId = "node-1",
            TopicCount = 7,
        }));

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.GetClusterSummaryAsync();

        Assert.True(response.IsSuccess);
        Assert.NotNull(response.Value);
        Assert.Equal("cluster-a", response.Value!.ClusterId);
        Assert.Equal(3, response.Value.NodeCount);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Get, handler.LastRequest!.Method);
        Assert.Equal("/api/v1/cluster", handler.LastRequest.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task GetClusterConfigAsync_RequestsClusterConfigRoute_AndParsesPayload()
    {
        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(new ClusterConfigDto
        {
            ClusterId = "cluster-a",
            SourceNodeId = "node-1",
            SourceNodeRole = "ControllerBroker",
            RegisteredNodeCount = 3,
            ManagedNodeCount = 3,
            ReplicationFactor = 3,
            MinInSyncReplicas = 2,
            EnableAutoFailover = true,
            AllowUncleanLeaderElection = false,
            DefaultPartitionCount = 6,
            DefaultTopicReplicationFactor = 2,
            DefaultTopicRetentionPeriod = "5d",
            DefaultTopicIsCompacted = true,
            StorageFileSegmentMaxBytes = 2_097_152,
            StorageFileIndexInterval = 8192,
        }));

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.GetClusterConfigAsync();

        Assert.True(response.IsSuccess);
        Assert.NotNull(response.Value);
        Assert.Equal("cluster-a", response.Value!.ClusterId);
        Assert.Equal("node-1", response.Value.SourceNodeId);
        Assert.Equal(3, response.Value.ManagedNodeCount);
        Assert.Equal(2, response.Value.MinInSyncReplicas);
        Assert.Equal(6, response.Value.DefaultPartitionCount);
        Assert.Equal(2, response.Value.DefaultTopicReplicationFactor);
        Assert.Equal("5d", response.Value.DefaultTopicRetentionPeriod);
        Assert.True(response.Value.DefaultTopicIsCompacted);
        Assert.Equal(2_097_152, response.Value.StorageFileSegmentMaxBytes);
        Assert.Equal(8192, response.Value.StorageFileIndexInterval);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Get, handler.LastRequest!.Method);
        Assert.Equal("/api/v1/cluster/config", handler.LastRequest.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task UpdateClusterConfigAsync_RequestsClusterConfigRoute_AndSendsPayload()
    {
        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(new ClusterConfigDto
        {
            ClusterId = "cluster-a",
            SourceNodeId = "node-1",
            ManagedNodeCount = 3,
            ReplicationFactor = 3,
            MinInSyncReplicas = 2,
            EnableAutoFailover = true,
            AllowUncleanLeaderElection = true,
            DefaultPartitionCount = 8,
            DefaultTopicReplicationFactor = 2,
            DefaultTopicRetentionPeriod = "12h",
            DefaultTopicIsCompacted = true,
            StorageFileSegmentMaxBytes = 4_194_304,
            StorageFileIndexInterval = 16_384,
        }));

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.UpdateClusterConfigAsync(new ClusterConfigUpdateDto
        {
            SourceNodeId = "node-1",
            ClusterId = "cluster-a",
            ReplicationFactor = 3,
            MinInSyncReplicas = 2,
            EnableAutoFailover = true,
            AllowUncleanLeaderElection = true,
            DefaultPartitionCount = 8,
            DefaultTopicReplicationFactor = 2,
            DefaultTopicRetentionPeriod = "12h",
            DefaultTopicIsCompacted = true,
            StorageFileSegmentMaxBytes = 4_194_304,
            StorageFileIndexInterval = 16_384,
        });

        Assert.True(response.IsSuccess);
        Assert.NotNull(response.Value);
        Assert.True(response.Value!.AllowUncleanLeaderElection);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Put, handler.LastRequest!.Method);
        Assert.Equal("/api/v1/cluster/config", handler.LastRequest.RequestUri!.PathAndQuery);

        var body = await handler.LastRequest.Content!.ReadAsStringAsync();
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        Assert.Equal("node-1", root.GetProperty("sourceNodeId").GetString());
        Assert.Equal("cluster-a", root.GetProperty("clusterId").GetString());
        Assert.Equal(3, root.GetProperty("replicationFactor").GetInt32());
        Assert.Equal(2, root.GetProperty("minInSyncReplicas").GetInt32());
        Assert.True(root.GetProperty("enableAutoFailover").GetBoolean());
        Assert.True(root.GetProperty("allowUncleanLeaderElection").GetBoolean());
        Assert.Equal(8, root.GetProperty("defaultPartitionCount").GetInt32());
        Assert.Equal(2, root.GetProperty("defaultTopicReplicationFactor").GetInt32());
        Assert.Equal("12h", root.GetProperty("defaultTopicRetentionPeriod").GetString());
        Assert.True(root.GetProperty("defaultTopicIsCompacted").GetBoolean());
        Assert.Equal(4_194_304, root.GetProperty("storageFileSegmentMaxBytes").GetInt64());
        Assert.Equal(16_384, root.GetProperty("storageFileIndexInterval").GetInt32());
    }

    [Fact]
    public async Task GetCurrentMetricsAsync_RequestsMetricsRoute_AndParsesPayload()
    {
        var timestamp = new DateTimeOffset(2026, 4, 11, 12, 0, 0, TimeSpan.Zero);
        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse<IReadOnlyList<StreamMetricDto>>(
            new[]
            {
                new StreamMetricDto
                {
                    Name = "orders.published",
                    Value = 12,
                    Unit = "messages",
                    Timestamp = timestamp,
                    Labels = new Dictionary<string, string> { ["topic"] = "orders" }
                }
            }));

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.GetCurrentMetricsAsync();

        Assert.True(response.IsSuccess);
        var metric = Assert.Single(response.Value!);
        Assert.Equal("orders.published", metric.Name);
        Assert.Equal(12, metric.Value);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Get, handler.LastRequest!.Method);
        Assert.Equal("/api/v1/metrics", handler.LastRequest.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task GetNodeHealthAsync_RequestsClusterNodeHealthRoute_AndParsesPayload()
    {
        var timestamp = new DateTime(2026, 4, 11, 12, 10, 0, DateTimeKind.Utc);
        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse<IReadOnlyList<NodeHealthDto>>(
            new[]
            {
                new NodeHealthDto
                {
                    NodeId = "node-1",
                    Status = "Running",
                    Timestamp = timestamp,
                    Uptime = TimeSpan.FromMinutes(42),
                    TopicCount = 5,
                    TotalMessagesIn = 1200,
                    TotalMessagesOut = 1188,
                    IngressBytes = 8192,
                    EgressBytes = 6144,
                    PendingMessages = 4,
                    StoredBytes = 4096,
                    DiskCapacityBytes = 16384,
                    DiskFreeBytes = 12288,
                    ActiveConsumerGroups = 2,
                }
            }));

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.GetNodeHealthAsync();

        Assert.True(response.IsSuccess);
        var health = Assert.Single(response.Value!);
        Assert.Equal("node-1", health.NodeId);
        Assert.Equal(4096, health.StoredBytes);
        Assert.Equal(8192, health.IngressBytes);
        Assert.Equal(12288, health.DiskFreeBytes);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Get, handler.LastRequest!.Method);
        Assert.Equal("/api/v1/cluster/nodes/health", handler.LastRequest.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task AdminReassignNodePartitionsAsync_RequestsNodeReassignRoute_AndParsesPayload()
    {
        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(new TheTechIdea.Beep.StreamandEvents.NodeAdminResult
        {
            Success = true,
            NodeId = "node-2"
        }));

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.AdminReassignNodePartitionsAsync("node-2");

        Assert.True(response.IsSuccess);
        Assert.NotNull(response.Value);
        Assert.Equal("node-2", response.Value!.NodeId);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal("/api/v1/cluster/nodes/node-2/live/reassign-partitions", handler.LastRequest.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task GetMetricSeriesAsync_EncodesMetricNames_InQueryString()
    {
        var timestamp = new DateTimeOffset(2026, 4, 11, 12, 5, 0, TimeSpan.Zero);
        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(new Dictionary<string, MetricSeriesDto>
        {
            ["messages_in_per_sec"] = new()
            {
                MetricName = "messages_in_per_sec",
                Points = new[]
                {
                    new MetricDataPointDto { Label = "orders", Value = 18, Timestamp = timestamp }
                }
            },
            ["messages/out"] = new()
            {
                MetricName = "messages/out",
                Points = new[]
                {
                    new MetricDataPointDto { Label = "payments", Value = 4, Timestamp = timestamp }
                }
            }
        }));

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.GetMetricSeriesAsync(new[] { "messages_in_per_sec", "messages/out" });

        Assert.True(response.IsSuccess);
        Assert.NotNull(response.Value);
        Assert.Equal(2, response.Value!.Count);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Get, handler.LastRequest!.Method);
        Assert.Equal(
            "/api/v1/metrics/series?metrics=messages_in_per_sec&metrics=messages%2Fout",
            handler.LastRequest.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task GetMetricHistoryAsync_PostsObservabilityHistoryRoute_AndSendsPayload()
    {
        var from = new DateTimeOffset(2026, 4, 11, 12, 0, 0, TimeSpan.Zero);
        var to = from.AddHours(1);

        using var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(new MetricHistoryDto
        {
            MetricName = "messages_in_per_sec",
            Resolution = "Raw",
            Points =
            [
                new MetricDataPointDto { Timestamp = from, Value = 12 },
                new MetricDataPointDto { Timestamp = from.AddMinutes(5), Value = 18 }
            ]
        }));

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://apiservice")
        };

        var client = new StreamingAdminHttpClient(httpClient);
        var response = await client.GetMetricHistoryAsync(new MetricHistoryQueryDto
        {
            MetricName = "messages_in_per_sec",
            From = from,
            To = to,
            Resolution = "Raw"
        });

        Assert.True(response.IsSuccess);
        Assert.NotNull(response.Value);
        Assert.Equal("messages_in_per_sec", response.Value!.MetricName);
        Assert.Equal(2, response.Value.Points.Count);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal("/api/v1/observability/metrics/history", handler.LastRequest.RequestUri!.PathAndQuery);

        var body = await handler.LastRequest.Content!.ReadAsStringAsync();
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        Assert.Equal("messages_in_per_sec", root.GetProperty("metricName").GetString());
        Assert.Equal("Raw", root.GetProperty("resolution").GetString());
        Assert.Equal(from, root.GetProperty("from").GetDateTimeOffset());
        Assert.Equal(to, root.GetProperty("to").GetDateTimeOffset());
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