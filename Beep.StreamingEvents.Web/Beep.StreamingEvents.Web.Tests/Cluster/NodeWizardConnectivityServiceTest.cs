using System.Net;
using System.Net.Http;
using System.Text;
using Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Cluster;

public sealed class NodeWizardConnectivityServiceTest
{
    [Fact]
    public async Task RunPreflightAsync_LoopbackPortConflictReportsError()
    {
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(CreateJsonResponse("Healthy")));
        using var httpClient = new HttpClient(handler);
        var service = new NodeWizardConnectivityService(httpClient, new StubPortProbe(canBind: false, "Address already in use"), new StubNetworkProbe());

        var result = await service.RunPreflightAsync(new NodeWizardDraft
        {
            Url = "http://localhost:9092",
            Port = 9092,
        }, Array.Empty<NodeSummaryDto>());

        Assert.Contains(result.Checks, check =>
            check.Key == "local-port"
            && check.Severity == NodeWizardValidationSeverity.Error
            && check.Message.Contains("in use", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunPreflightAsync_UnhealthySeedFailsExistingClusterJoin()
    {
        using var handler = new StubHttpMessageHandler((request, _) => Task.FromResult(
            request.RequestUri!.AbsolutePath.Equals("/info", StringComparison.OrdinalIgnoreCase)
                ? CreateInfoResponse()
                : request.RequestUri.Host.Equals("seed-a", StringComparison.OrdinalIgnoreCase)
                    ? CreateJsonResponse("Unhealthy")
                    : CreateJsonResponse("Healthy")));
        using var httpClient = new HttpClient(handler);
        var service = new NodeWizardConnectivityService(httpClient, new StubPortProbe(canBind: true, errorMessage: null), new StubNetworkProbe(), new StubPingProbe());

        var result = await service.RunPreflightAsync(new NodeWizardDraft
        {
            Url = "http://localhost:9092",
            Port = 9092,
            ClusterSeedsText = "http://seed-a:9091",
        }, new[] { CreateNode("node-broker-1") });

        Assert.Contains(result.Checks, check =>
            check.Key == "seed:http://seed-a:9091"
            && check.Severity == NodeWizardValidationSeverity.Error
            && check.Message.Contains("unhealthy", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunPreflightAsync_HighSeedLatencyProducesWarning()
    {
        using var handler = new StubHttpMessageHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(150, cancellationToken);
            return CreateInfoResponse();
        });
        using var httpClient = new HttpClient(handler);
        var service = new NodeWizardConnectivityService(httpClient, new StubPortProbe(canBind: true, errorMessage: null), new StubNetworkProbe(), new StubPingProbe());

        var result = await service.RunPreflightAsync(new NodeWizardDraft
        {
            Url = "http://localhost:9092",
            Port = 9092,
            ClusterSeedsText = "http://seed-a:9091",
        }, new[] { CreateNode("node-broker-1") });

        Assert.Contains(result.Checks, check =>
            check.Key == "seed:http://seed-a:9091"
            && check.Severity == NodeWizardValidationSeverity.Warning
            && check.Message.Contains("latency", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunPreflightAsync_AdvertisedEndpointFailureIsWarningForFreshNode()
    {
        using var handler = new StubHttpMessageHandler((request, _) =>
        {
            if (request.RequestUri!.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                throw new HttpRequestException("Connection refused");

            return Task.FromResult(CreateJsonResponse("Healthy"));
        });
        using var httpClient = new HttpClient(handler);
        var service = new NodeWizardConnectivityService(httpClient, new StubPortProbe(canBind: true, errorMessage: null), new StubNetworkProbe(), new StubPingProbe());

        var result = await service.RunPreflightAsync(new NodeWizardDraft
        {
            Url = "http://localhost:9092",
            Port = 9092,
        }, Array.Empty<NodeSummaryDto>());

        Assert.Contains(result.Checks, check =>
            check.Key == "advertised-health"
            && check.Severity == NodeWizardValidationSeverity.Warning
            && check.Message.Contains("could not be reached", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunPreflightAsync_UnresolvableSeedHostReportsDnsError()
    {
        using var handler = new StubHttpMessageHandler((request, _) => Task.FromResult(
            request.RequestUri!.AbsolutePath.Equals("/info", StringComparison.OrdinalIgnoreCase)
                ? CreateInfoResponse()
                : CreateJsonResponse("Healthy")));
        using var httpClient = new HttpClient(handler);
        var networkProbe = new StubNetworkProbe(
            resolveHostAsync: host => host.Equals("seed-a", StringComparison.OrdinalIgnoreCase)
                ? new NodeWizardHostResolutionResult(false, 0, "Name or service not known")
                : new NodeWizardHostResolutionResult(true, 1),
            probeTcpAsync: (_, _) => new NodeWizardTcpProbeResult(NodeWizardTcpProbeOutcome.Connected));
        var service = new NodeWizardConnectivityService(httpClient, new StubPortProbe(canBind: true, errorMessage: null), networkProbe, new StubPingProbe());

        var result = await service.RunPreflightAsync(new NodeWizardDraft
        {
            Url = "http://localhost:9092",
            Port = 9092,
            ClusterSeedsText = "http://seed-a:9091",
        }, new[] { CreateNode("node-broker-1") });

        Assert.Contains(result.Checks, check =>
            check.Key == "seed-dns:http://seed-a:9091"
            && check.Severity == NodeWizardValidationSeverity.Error
            && check.Message.Contains("could not be resolved", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunPreflightAsync_SeedTcpRefusedReportsError()
    {
        using var handler = new StubHttpMessageHandler((request, _) => Task.FromResult(
            request.RequestUri!.AbsolutePath.Equals("/info", StringComparison.OrdinalIgnoreCase)
                ? CreateInfoResponse()
                : CreateJsonResponse("Healthy")));
        using var httpClient = new HttpClient(handler);
        var networkProbe = new StubNetworkProbe(
            resolveHostAsync: _ => new NodeWizardHostResolutionResult(true, 1),
            probeTcpAsync: (host, _) => host.Equals("seed-a", StringComparison.OrdinalIgnoreCase)
                ? new NodeWizardTcpProbeResult(NodeWizardTcpProbeOutcome.Refused, "Connection refused")
                : new NodeWizardTcpProbeResult(NodeWizardTcpProbeOutcome.Connected));
        var service = new NodeWizardConnectivityService(httpClient, new StubPortProbe(canBind: true, errorMessage: null), networkProbe, new StubPingProbe());

        var result = await service.RunPreflightAsync(new NodeWizardDraft
        {
            Url = "http://localhost:9092",
            Port = 9092,
            ClusterSeedsText = "http://seed-a:9091",
        }, new[] { CreateNode("node-broker-1") });

        Assert.Contains(result.Checks, check =>
            check.Key == "seed-tcp:http://seed-a:9091/"
            && check.Severity == NodeWizardValidationSeverity.Error
            && check.Message.Contains("refused", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunPreflightAsync_MixedStorageProvidersReportWarning()
    {
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(CreateJsonResponse("Healthy")));
        using var httpClient = new HttpClient(handler);
        var service = new NodeWizardConnectivityService(httpClient, new StubPortProbe(canBind: true, errorMessage: null), new StubNetworkProbe(), new StubPingProbe());

        var result = await service.RunPreflightAsync(new NodeWizardDraft
        {
            Url = "http://localhost:9092",
            Port = 9092,
            StorageProvider = "redis",
        }, new[] { CreateNode("node-broker-1") });

        Assert.Contains(result.Checks, check =>
            check.Key == "storage-compatibility"
            && check.Severity == NodeWizardValidationSeverity.Warning
            && check.Message.Contains("Mixed storage providers", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunPreflightAsync_RemoteAdvertisedPortAlreadyOccupiedReportsError()
    {
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(CreateJsonResponse("Healthy")));
        using var httpClient = new HttpClient(handler);
        var networkProbe = new StubNetworkProbe(
            resolveHostAsync: _ => new NodeWizardHostResolutionResult(true, 1),
            probeTcpAsync: (host, _) => host.Equals("node-remote", StringComparison.OrdinalIgnoreCase)
                ? new NodeWizardTcpProbeResult(NodeWizardTcpProbeOutcome.Connected)
                : new NodeWizardTcpProbeResult(NodeWizardTcpProbeOutcome.Connected));
        var service = new NodeWizardConnectivityService(httpClient, new StubPortProbe(canBind: true, errorMessage: null), networkProbe, new StubPingProbe());

        var result = await service.RunPreflightAsync(new NodeWizardDraft
        {
            Url = "http://node-remote:9092",
            Port = 9092,
        }, Array.Empty<NodeSummaryDto>());

        Assert.Contains(result.Checks, check =>
            check.Key == "advertised-port"
            && check.Severity == NodeWizardValidationSeverity.Error
            && check.Message.Contains("occupied", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunPreflightAsync_SeedVersionMismatchReportsWarning()
    {
        using var handler = new StubHttpMessageHandler((request, _) => Task.FromResult(
            request.RequestUri!.AbsolutePath.Equals("/info", StringComparison.OrdinalIgnoreCase)
                ? CreateInfoResponse(version: "9.9.9")
                : CreateJsonResponse("Healthy")));
        using var httpClient = new HttpClient(handler);
        var service = new NodeWizardConnectivityService(httpClient, new StubPortProbe(canBind: true, errorMessage: null), new StubNetworkProbe(), new StubPingProbe());

        var result = await service.RunPreflightAsync(new NodeWizardDraft
        {
            Url = "http://localhost:9092",
            Port = 9092,
            ClusterSeedsText = "http://seed-a:9091",
        }, new[] { CreateNode("node-broker-1") });

        Assert.Contains(result.Checks, check =>
            check.Key == "seed-version:http://seed-a:9091/"
            && check.Severity == NodeWizardValidationSeverity.Warning
            && check.Message.Contains("Compatibility is not guaranteed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunPreflightAsync_SeedClockDriftReportsWarning()
    {
        var remoteTime = DateTimeOffset.UtcNow.AddSeconds(-15);
        using var handler = new StubHttpMessageHandler((request, _) => Task.FromResult(
            request.RequestUri!.AbsolutePath.Equals("/info", StringComparison.OrdinalIgnoreCase)
                ? CreateInfoResponse(serverUtc: remoteTime)
                : CreateJsonResponse("Healthy")));
        using var httpClient = new HttpClient(handler);
        var service = new NodeWizardConnectivityService(httpClient, new StubPortProbe(canBind: true, errorMessage: null), new StubNetworkProbe(), new StubPingProbe());

        var result = await service.RunPreflightAsync(new NodeWizardDraft
        {
            Url = "http://localhost:9092",
            Port = 9092,
            ClusterSeedsText = "http://seed-a:9091",
        }, new[] { CreateNode("node-broker-1") });

        Assert.Contains(result.Checks, check =>
            check.Key == "seed-clock:http://seed-a:9091/"
            && check.Severity == NodeWizardValidationSeverity.Warning
            && check.Message.Contains("differs from local time", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunPreflightAsync_SeedPingTimeoutReportsWarning()
    {
        using var handler = new StubHttpMessageHandler((request, _) => Task.FromResult(
            request.RequestUri!.AbsolutePath.Equals("/info", StringComparison.OrdinalIgnoreCase)
                ? CreateInfoResponse()
                : CreateJsonResponse("Healthy")));
        using var httpClient = new HttpClient(handler);
        var service = new NodeWizardConnectivityService(
            httpClient,
            new StubPortProbe(canBind: true, errorMessage: null),
            new StubNetworkProbe(),
            new StubPingProbe((_, _) => new NodeWizardPingProbeResult(NodeWizardPingProbeOutcome.TimedOut)));

        var result = await service.RunPreflightAsync(new NodeWizardDraft
        {
            Url = "http://localhost:9092",
            Port = 9092,
            ClusterSeedsText = "http://seed-a:9091",
        }, new[] { CreateNode("node-broker-1") });

        Assert.Contains(result.Checks, check =>
            check.Key == "seed-ping:http://seed-a:9091/"
            && check.Severity == NodeWizardValidationSeverity.Warning
            && check.Message.Contains("TCP and HTTP checks remain authoritative", StringComparison.OrdinalIgnoreCase));
    }

    private static HttpResponseMessage CreateJsonResponse(string status)
        => new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                $"{{\"status\":\"{status}\"}}",
                Encoding.UTF8,
                "application/json")
        };

    private static HttpResponseMessage CreateInfoResponse(string version = "1.0.0.0", DateTimeOffset? serverUtc = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                $"{{\"version\":\"{version}\",\"serverUtc\":\"{(serverUtc ?? DateTimeOffset.UtcNow):O}\"}}",
                Encoding.UTF8,
                "application/json")
        };
        response.Headers.Date = serverUtc ?? DateTimeOffset.UtcNow;
        return response;
    }

    private static NodeSummaryDto CreateNode(string nodeId)
        => new()
        {
            NodeId = nodeId,
            ClusterId = "cluster-alpha",
            Role = "Broker",
            Status = "Running",
            Host = "localhost",
            Port = 9091,
            Url = "http://localhost:9091",
            StorageProvider = "file",
            ClusterSeedCount = 1,
            ReplicationFactor = 1,
            AssignedPartitionCount = 0,
        };

    private sealed class StubPortProbe(bool canBind, string? errorMessage) : INodeWizardPortProbe
    {
        public bool TryBindLocalPort(int port, out string? error)
        {
            error = errorMessage;
            return canBind;
        }
    }

    private sealed class StubNetworkProbe(
        Func<string, NodeWizardHostResolutionResult>? resolveHostAsync = null,
        Func<string, int, NodeWizardTcpProbeResult>? probeTcpAsync = null) : INodeWizardNetworkProbe
    {
        public Task<NodeWizardHostResolutionResult> ResolveHostAsync(string host, CancellationToken ct)
            => Task.FromResult(resolveHostAsync?.Invoke(host) ?? new NodeWizardHostResolutionResult(true, 1));

        public Task<NodeWizardTcpProbeResult> ProbeTcpAsync(string host, int port, CancellationToken ct)
            => Task.FromResult(probeTcpAsync?.Invoke(host, port) ?? new NodeWizardTcpProbeResult(NodeWizardTcpProbeOutcome.Connected));
    }

    private sealed class StubPingProbe(Func<string, CancellationToken, NodeWizardPingProbeResult>? handler = null) : INodeWizardPingProbe
    {
        public Task<NodeWizardPingProbeResult> PingAsync(string host, CancellationToken ct)
            => Task.FromResult(handler?.Invoke(host, ct) ?? new NodeWizardPingProbeResult(NodeWizardPingProbeOutcome.Success, 1));
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => handler(request, cancellationToken);
    }
}