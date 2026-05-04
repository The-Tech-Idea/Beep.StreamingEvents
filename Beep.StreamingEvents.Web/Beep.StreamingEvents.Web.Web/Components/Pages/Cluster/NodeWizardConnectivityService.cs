using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

internal sealed record NodeWizardProbeCheck(
    string Key,
    string Title,
    NodeWizardValidationSeverity Severity,
    string Message,
    double? LatencyMs = null);

internal sealed record NodeWizardPreflightResult(
    IReadOnlyList<NodeWizardProbeCheck> Checks,
    DateTimeOffset CheckedAt)
{
    public static NodeWizardPreflightResult Empty { get; } = new(Array.Empty<NodeWizardProbeCheck>(), DateTimeOffset.MinValue);

    public bool HasErrors => Checks.Any(check => check.Severity == NodeWizardValidationSeverity.Error);
}

internal interface INodeWizardPortProbe
{
    bool TryBindLocalPort(int port, out string? errorMessage);
}

internal enum NodeWizardTcpProbeOutcome
{
    Connected,
    Refused,
    TimedOut,
    Unreachable,
    Failed,
}

internal sealed record NodeWizardHostResolutionResult(bool Success, int AddressCount = 0, string? ErrorMessage = null);

internal sealed record NodeWizardTcpProbeResult(NodeWizardTcpProbeOutcome Outcome, string? ErrorMessage = null);

internal enum NodeWizardPingProbeOutcome
{
    Success,
    TimedOut,
    Unreachable,
    Unsupported,
    Failed,
}

internal sealed record NodeWizardPingProbeResult(
    NodeWizardPingProbeOutcome Outcome,
    long? RoundtripTimeMs = null,
    string? ErrorMessage = null);

internal sealed record NodeWizardSeedInfoResult(
    bool Success,
    string? Version = null,
    DateTimeOffset? ServerUtc = null,
    string? ErrorMessage = null,
    double? LatencyMs = null);

internal interface INodeWizardNetworkProbe
{
    Task<NodeWizardHostResolutionResult> ResolveHostAsync(string host, CancellationToken ct);
    Task<NodeWizardTcpProbeResult> ProbeTcpAsync(string host, int port, CancellationToken ct);
}

internal interface INodeWizardPingProbe
{
    Task<NodeWizardPingProbeResult> PingAsync(string host, CancellationToken ct);
}

internal sealed class NodeWizardConnectivityService
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly string _currentNodeVersion = typeof(BeepStreamConfigFile).Assembly.GetName().Version?.ToString() ?? "1.0.0";

    private readonly HttpClient _httpClient;
    private readonly INodeWizardPortProbe _portProbe;
    private readonly INodeWizardNetworkProbe _networkProbe;
    private readonly INodeWizardPingProbe _pingProbe;

    public NodeWizardConnectivityService(HttpClient httpClient)
        : this(httpClient, new NodeWizardPortProbe(), new NodeWizardNetworkProbe(), new NodeWizardPingProbe())
    {
    }

    internal NodeWizardConnectivityService(HttpClient httpClient, INodeWizardPortProbe portProbe)
        : this(httpClient, portProbe, new NodeWizardNetworkProbe(), new NodeWizardPingProbe())
    {
    }

    internal NodeWizardConnectivityService(HttpClient httpClient, INodeWizardPortProbe portProbe, INodeWizardNetworkProbe networkProbe)
        : this(httpClient, portProbe, networkProbe, new NodeWizardPingProbe())
    {
    }

    internal NodeWizardConnectivityService(HttpClient httpClient, INodeWizardPortProbe portProbe, INodeWizardNetworkProbe networkProbe, INodeWizardPingProbe pingProbe)
    {
        _httpClient = httpClient;
        _portProbe = portProbe;
        _networkProbe = networkProbe;
        _pingProbe = pingProbe;
    }

    public async Task<NodeWizardPreflightResult> RunPreflightAsync(
        NodeWizardDraft draft,
        IReadOnlyList<NodeSummaryDto> existingNodes,
        CancellationToken ct = default)
    {
        var checks = new List<NodeWizardProbeCheck>();

            checks.Add(BuildStorageCompatibilityCheck(draft, existingNodes));

        if (Uri.TryCreate(draft.Url, UriKind.Absolute, out var advertisedUri))
        {
            checks.Add(await ProbeHostResolutionAsync(
                    advertisedUri.Host,
                    key: "advertised-host",
                    title: "Advertised host resolution",
                    failWhenUnavailable: true,
                    ct)
                .ConfigureAwait(false));
            checks.Add(RunPortAvailabilityCheck(advertisedUri, draft.Port));
            checks.Add(await ProbeAdvertisedPortAvailabilityAsync(advertisedUri, ct).ConfigureAwait(false));
            checks.Add(await ProbeHealthEndpointAsync(
                    BuildHealthUri(advertisedUri),
                    key: "advertised-health",
                    title: "Advertised endpoint health",
                    failWhenUnavailable: false,
                    ct)
                .ConfigureAwait(false));
        }

        var seedUrls = draft.GetClusterSeeds();
        if (seedUrls.Count == 0)
        {
            checks.Add(new NodeWizardProbeCheck(
                "seed-summary",
                "Seed connectivity",
                existingNodes.Count > 0 ? NodeWizardValidationSeverity.Warning : NodeWizardValidationSeverity.Info,
                existingNodes.Count > 0
                    ? "No seed nodes were supplied, so cluster join connectivity has not been verified."
                    : "No seed nodes are required for the first node in a new cluster."));
        }
        else
        {
            foreach (var seedUrl in seedUrls)
            {
                if (!Uri.TryCreate(seedUrl, UriKind.Absolute, out var seedUri))
                {
                    checks.Add(new NodeWizardProbeCheck(
                        $"seed:{seedUrl}",
                        $"Seed {seedUrl}",
                        NodeWizardValidationSeverity.Error,
                        "Seed URL is not a valid absolute HTTP or HTTPS address."));
                    continue;
                }

                checks.Add(await ProbeHostResolutionAsync(
                        seedUri.Host,
                        key: $"seed-dns:{seedUrl}",
                        title: $"Seed DNS {seedUri.Host}",
                        failWhenUnavailable: true,
                        ct)
                    .ConfigureAwait(false));
                checks.Add(await ProbeSeedPingAsync(seedUri, ct).ConfigureAwait(false));
                checks.Add(await ProbeSeedTcpConnectivityAsync(seedUri, ct).ConfigureAwait(false));
                checks.Add(await ProbeHealthEndpointAsync(
                        BuildHealthUri(seedUri),
                        key: $"seed:{seedUrl}",
                        title: $"Seed {seedUri.Host}:{seedUri.Port}",
                        failWhenUnavailable: true,
                        ct)
                    .ConfigureAwait(false));
                checks.AddRange(await ProbeSeedCompatibilityAsync(seedUri, ct).ConfigureAwait(false));
            }
        }

        return new NodeWizardPreflightResult(checks, DateTimeOffset.UtcNow);
    }

    private static NodeWizardProbeCheck BuildStorageCompatibilityCheck(NodeWizardDraft draft, IReadOnlyList<NodeSummaryDto> existingNodes)
    {
        var draftProvider = NormalizeProvider(draft.StorageProvider);
        var existingProviders = existingNodes
            .Select(static node => NormalizeProvider(node.StorageProvider))
            .Where(static provider => provider is not null)
            .Cast<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(static provider => provider, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (draftProvider is null)
        {
            return new NodeWizardProbeCheck(
                "storage-compatibility",
                "Storage compatibility",
                NodeWizardValidationSeverity.Warning,
                "Storage provider compatibility could not be evaluated because no storage provider is selected.");
        }

        if (existingProviders.Length == 0)
        {
            return new NodeWizardProbeCheck(
                "storage-compatibility",
                "Storage compatibility",
                NodeWizardValidationSeverity.Info,
                $"This is the first registered node using {draftProvider} storage, so there is no existing cluster storage baseline yet.");
        }

        if (existingProviders.Contains(draftProvider, StringComparer.OrdinalIgnoreCase))
        {
            return new NodeWizardProbeCheck(
                "storage-compatibility",
                "Storage compatibility",
                NodeWizardValidationSeverity.Info,
                $"Existing registered nodes already use {draftProvider} storage, so the node matches the cluster storage baseline.");
        }

        return new NodeWizardProbeCheck(
            "storage-compatibility",
            "Storage compatibility",
            NodeWizardValidationSeverity.Warning,
            $"Existing registered nodes use {string.Join(", ", existingProviders)} storage, while this node is configured for {draftProvider}. Mixed storage providers may need additional operational validation.");
    }

    public async Task<NodeWizardProbeCheck> ProbeAdvertisedHealthAsync(
        string advertisedUrl,
        CancellationToken ct = default)
    {
        if (!Uri.TryCreate(advertisedUrl, UriKind.Absolute, out var advertisedUri))
        {
            return new NodeWizardProbeCheck(
                "node-health",
                "New node health endpoint",
                NodeWizardValidationSeverity.Error,
                "Advertised URL is not a valid absolute HTTP or HTTPS URL.");
        }

        return await ProbeHealthEndpointAsync(
                BuildHealthUri(advertisedUri),
                key: "node-health",
                title: "New node health endpoint",
                failWhenUnavailable: true,
                ct)
            .ConfigureAwait(false);
    }

    public async Task<NodeWizardNodeAppearanceResult> WaitForNodeAppearanceAsync(
        string nodeId,
        Func<CancellationToken, Task<OperationResult<IReadOnlyList<NodeSummaryDto>>>> loadNodesAsync,
        TimeSpan timeout,
        TimeSpan pollInterval,
        CancellationToken ct = default)
    {
        var attempts = 0;
        var startedAt = Stopwatch.StartNew();
        IReadOnlyList<NodeSummaryDto> latestNodes = Array.Empty<NodeSummaryDto>();
        string? lastError = null;

        while (startedAt.Elapsed < timeout)
        {
            ct.ThrowIfCancellationRequested();
            attempts++;

            var result = await loadNodesAsync(ct).ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
            {
                latestNodes = result.Value;
                var node = latestNodes.FirstOrDefault(candidate =>
                    string.Equals(candidate.NodeId, nodeId, StringComparison.OrdinalIgnoreCase));
                if (node is not null)
                {
                    return new NodeWizardNodeAppearanceResult(
                        node,
                        latestNodes,
                        attempts,
                        NodeWizardValidationSeverity.Info,
                        $"Node '{nodeId}' appeared in the cluster after {attempts} poll{(attempts == 1 ? string.Empty : "s")} with status '{node.Status}'.");
                }

                lastError = null;
            }
            else
            {
                latestNodes = Array.Empty<NodeSummaryDto>();
                lastError = result.ErrorMessage ?? "Failed to poll the cluster node list.";
            }

            var remaining = timeout - startedAt.Elapsed;
            if (remaining <= TimeSpan.Zero)
                break;

            await Task.Delay(remaining < pollInterval ? remaining : pollInterval, ct).ConfigureAwait(false);
        }

        var detail = lastError is null
            ? $"Node '{nodeId}' did not appear in the cluster within {timeout.TotalSeconds:F0} seconds."
            : $"Node '{nodeId}' did not appear in the cluster within {timeout.TotalSeconds:F0} seconds. Last poll error: {lastError}";

        return new NodeWizardNodeAppearanceResult(
            Node: null,
            Nodes: latestNodes,
            Attempts: attempts,
            Severity: NodeWizardValidationSeverity.Error,
            Message: detail);
    }

    private async Task<NodeWizardProbeCheck> ProbeHostResolutionAsync(
        string host,
        string key,
        string title,
        bool failWhenUnavailable,
        CancellationToken ct)
    {
        if (IsLocalHost(host))
        {
            return new NodeWizardProbeCheck(
                key,
                title,
                NodeWizardValidationSeverity.Info,
                $"Host '{host}' resolves as a local loopback endpoint.");
        }

        var result = await _networkProbe.ResolveHostAsync(host, ct).ConfigureAwait(false);
        if (result.Success)
        {
            return new NodeWizardProbeCheck(
                key,
                title,
                NodeWizardValidationSeverity.Info,
                $"Host '{host}' resolved to {result.AddressCount} address{(result.AddressCount == 1 ? string.Empty : "es")}.");
        }

        return new NodeWizardProbeCheck(
            key,
            title,
            failWhenUnavailable ? NodeWizardValidationSeverity.Error : NodeWizardValidationSeverity.Warning,
            $"Host '{host}' could not be resolved. {result.ErrorMessage}");
    }

    private async Task<NodeWizardProbeCheck> ProbeAdvertisedPortAvailabilityAsync(Uri advertisedUri, CancellationToken ct)
    {
        if (IsLocalHost(advertisedUri.Host))
        {
            return new NodeWizardProbeCheck(
                "advertised-port",
                "Advertised port occupancy",
                NodeWizardValidationSeverity.Info,
                "Local port availability is validated with a direct bind check.");
        }

        var tcp = await _networkProbe.ProbeTcpAsync(advertisedUri.Host, advertisedUri.Port, ct).ConfigureAwait(false);
        return tcp.Outcome switch
        {
            NodeWizardTcpProbeOutcome.Connected => new NodeWizardProbeCheck(
                "advertised-port",
                "Advertised port occupancy",
                NodeWizardValidationSeverity.Error,
                $"{advertisedUri.Host}:{advertisedUri.Port} is already accepting TCP connections, so the advertised port appears occupied."),
            NodeWizardTcpProbeOutcome.Refused => new NodeWizardProbeCheck(
                "advertised-port",
                "Advertised port occupancy",
                NodeWizardValidationSeverity.Info,
                $"{advertisedUri.Host}:{advertisedUri.Port} refused the TCP probe, which usually means the port is not currently occupied."),
            NodeWizardTcpProbeOutcome.TimedOut => new NodeWizardProbeCheck(
                "advertised-port",
                "Advertised port occupancy",
                NodeWizardValidationSeverity.Warning,
                $"TCP probe to {advertisedUri.Host}:{advertisedUri.Port} timed out, so remote port availability could not be confirmed."),
            NodeWizardTcpProbeOutcome.Unreachable => new NodeWizardProbeCheck(
                "advertised-port",
                "Advertised port occupancy",
                NodeWizardValidationSeverity.Warning,
                $"TCP probe to {advertisedUri.Host}:{advertisedUri.Port} failed because the host was unreachable. {tcp.ErrorMessage}"),
            _ => new NodeWizardProbeCheck(
                "advertised-port",
                "Advertised port occupancy",
                NodeWizardValidationSeverity.Warning,
                $"TCP probe to {advertisedUri.Host}:{advertisedUri.Port} could not confirm port availability. {tcp.ErrorMessage}"),
        };
    }

    private async Task<NodeWizardProbeCheck> ProbeSeedPingAsync(Uri seedUri, CancellationToken ct)
    {
        var ping = await _pingProbe.PingAsync(seedUri.Host, ct).ConfigureAwait(false);
        return ping.Outcome switch
        {
            NodeWizardPingProbeOutcome.Success => new NodeWizardProbeCheck(
                $"seed-ping:{seedUri}",
                $"Seed ping {seedUri.Host}",
                NodeWizardValidationSeverity.Info,
                $"ICMP ping to {seedUri.Host} succeeded in {ping.RoundtripTimeMs ?? 0} ms.",
                ping.RoundtripTimeMs),
            NodeWizardPingProbeOutcome.TimedOut => new NodeWizardProbeCheck(
                $"seed-ping:{seedUri}",
                $"Seed ping {seedUri.Host}",
                NodeWizardValidationSeverity.Warning,
                $"ICMP ping to {seedUri.Host} timed out. TCP and HTTP checks remain authoritative."),
            NodeWizardPingProbeOutcome.Unreachable => new NodeWizardProbeCheck(
                $"seed-ping:{seedUri}",
                $"Seed ping {seedUri.Host}",
                NodeWizardValidationSeverity.Warning,
                $"ICMP ping to {seedUri.Host} was unreachable. {ping.ErrorMessage}"),
            NodeWizardPingProbeOutcome.Unsupported => new NodeWizardProbeCheck(
                $"seed-ping:{seedUri}",
                $"Seed ping {seedUri.Host}",
                NodeWizardValidationSeverity.Warning,
                $"ICMP ping could not be used for {seedUri.Host}. {ping.ErrorMessage}"),
            _ => new NodeWizardProbeCheck(
                $"seed-ping:{seedUri}",
                $"Seed ping {seedUri.Host}",
                NodeWizardValidationSeverity.Warning,
                $"ICMP ping to {seedUri.Host} failed. {ping.ErrorMessage}"),
        };
    }

    private async Task<NodeWizardProbeCheck> ProbeSeedTcpConnectivityAsync(Uri seedUri, CancellationToken ct)
    {
        var tcp = await _networkProbe.ProbeTcpAsync(seedUri.Host, seedUri.Port, ct).ConfigureAwait(false);
        return tcp.Outcome switch
        {
            NodeWizardTcpProbeOutcome.Connected => new NodeWizardProbeCheck(
                $"seed-tcp:{seedUri}",
                $"Seed TCP {seedUri.Host}:{seedUri.Port}",
                NodeWizardValidationSeverity.Info,
                $"TCP connection to {seedUri.Host}:{seedUri.Port} succeeded."),
            NodeWizardTcpProbeOutcome.Refused => new NodeWizardProbeCheck(
                $"seed-tcp:{seedUri}",
                $"Seed TCP {seedUri.Host}:{seedUri.Port}",
                NodeWizardValidationSeverity.Error,
                $"TCP connection to {seedUri.Host}:{seedUri.Port} was refused."),
            NodeWizardTcpProbeOutcome.TimedOut => new NodeWizardProbeCheck(
                $"seed-tcp:{seedUri}",
                $"Seed TCP {seedUri.Host}:{seedUri.Port}",
                NodeWizardValidationSeverity.Error,
                $"TCP connection to {seedUri.Host}:{seedUri.Port} timed out."),
            NodeWizardTcpProbeOutcome.Unreachable => new NodeWizardProbeCheck(
                $"seed-tcp:{seedUri}",
                $"Seed TCP {seedUri.Host}:{seedUri.Port}",
                NodeWizardValidationSeverity.Error,
                $"Host {seedUri.Host}:{seedUri.Port} was unreachable. {tcp.ErrorMessage}"),
            _ => new NodeWizardProbeCheck(
                $"seed-tcp:{seedUri}",
                $"Seed TCP {seedUri.Host}:{seedUri.Port}",
                NodeWizardValidationSeverity.Error,
                $"TCP connection to {seedUri.Host}:{seedUri.Port} failed. {tcp.ErrorMessage}"),
        };
    }

    private async Task<IReadOnlyList<NodeWizardProbeCheck>> ProbeSeedCompatibilityAsync(Uri seedUri, CancellationToken ct)
    {
        var result = await ProbeSeedInfoAsync(seedUri, ct).ConfigureAwait(false);
        var checks = new List<NodeWizardProbeCheck>(capacity: 2);

        if (!result.Success)
        {
            checks.Add(new NodeWizardProbeCheck(
                $"seed-version:{seedUri}",
                $"Seed version {seedUri.Host}:{seedUri.Port}",
                NodeWizardValidationSeverity.Warning,
                $"Seed version compatibility could not be confirmed. {result.ErrorMessage}"));
            checks.Add(new NodeWizardProbeCheck(
                $"seed-clock:{seedUri}",
                $"Seed clock drift {seedUri.Host}:{seedUri.Port}",
                NodeWizardValidationSeverity.Warning,
                $"Seed clock drift could not be measured. {result.ErrorMessage}"));
            return checks;
        }

        if (string.IsNullOrWhiteSpace(result.Version))
        {
            checks.Add(new NodeWizardProbeCheck(
                $"seed-version:{seedUri}",
                $"Seed version {seedUri.Host}:{seedUri.Port}",
                NodeWizardValidationSeverity.Warning,
                "Seed version was not returned by the remote node."));
        }
        else if (string.Equals(result.Version, _currentNodeVersion, StringComparison.OrdinalIgnoreCase))
        {
            checks.Add(new NodeWizardProbeCheck(
                $"seed-version:{seedUri}",
                $"Seed version {seedUri.Host}:{seedUri.Port}",
                NodeWizardValidationSeverity.Info,
                $"Seed version {result.Version} matches the current node engine version."));
        }
        else
        {
            checks.Add(new NodeWizardProbeCheck(
                $"seed-version:{seedUri}",
                $"Seed version {seedUri.Host}:{seedUri.Port}",
                NodeWizardValidationSeverity.Warning,
                $"Seed version {result.Version} differs from current {_currentNodeVersion}. Compatibility is not guaranteed."));
        }

        if (!result.ServerUtc.HasValue)
        {
            checks.Add(new NodeWizardProbeCheck(
                $"seed-clock:{seedUri}",
                $"Seed clock drift {seedUri.Host}:{seedUri.Port}",
                NodeWizardValidationSeverity.Warning,
                "Seed clock could not be determined from the remote node info response."));
            return checks;
        }

        var latencyAdjustment = TimeSpan.FromMilliseconds((result.LatencyMs ?? 0d) / 2d);
        var adjustedDrift = (DateTimeOffset.UtcNow - result.ServerUtc.Value).Duration() - latencyAdjustment;
        if (adjustedDrift < TimeSpan.Zero)
            adjustedDrift = TimeSpan.Zero;

        if (adjustedDrift > TimeSpan.FromSeconds(5))
        {
            checks.Add(new NodeWizardProbeCheck(
                $"seed-clock:{seedUri}",
                $"Seed clock drift {seedUri.Host}:{seedUri.Port}",
                NodeWizardValidationSeverity.Warning,
                $"Seed clock differs from local time by approximately {adjustedDrift.TotalSeconds:F1} seconds."));
        }
        else
        {
            checks.Add(new NodeWizardProbeCheck(
                $"seed-clock:{seedUri}",
                $"Seed clock drift {seedUri.Host}:{seedUri.Port}",
                NodeWizardValidationSeverity.Info,
                $"Seed clock drift is within tolerance at approximately {adjustedDrift.TotalSeconds:F1} seconds."));
        }

        return checks;
    }

    private async Task<NodeWizardSeedInfoResult> ProbeSeedInfoAsync(Uri seedUri, CancellationToken ct)
    {
        var endpoint = new Uri(seedUri, "/info");
        var sw = Stopwatch.StartNew();

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            using var response = await _httpClient.SendAsync(request, ct).ConfigureAwait(false);
            var latencyMs = sw.Elapsed.TotalMilliseconds;
            if (!response.IsSuccessStatusCode)
            {
                return new NodeWizardSeedInfoResult(
                    Success: false,
                    ErrorMessage: $"{endpoint} returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).",
                    LatencyMs: latencyMs);
            }

            var payload = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var info = JsonSerializer.Deserialize<NodeInfoProbePayload>(payload, _jsonOptions);
            if (info is null)
            {
                return new NodeWizardSeedInfoResult(
                    Success: false,
                    ErrorMessage: $"{endpoint} returned an unreadable /info payload.",
                    LatencyMs: latencyMs);
            }

            var serverUtc = info.ServerUtc ?? response.Headers.Date;
            return new NodeWizardSeedInfoResult(
                Success: true,
                Version: info.Version,
                ServerUtc: serverUtc,
                LatencyMs: latencyMs);
        }
        catch (Exception ex)
        {
            return new NodeWizardSeedInfoResult(
                Success: false,
                ErrorMessage: $"{endpoint} could not be reached. {ex.Message}");
        }
    }

    private NodeWizardProbeCheck RunPortAvailabilityCheck(Uri advertisedUri, int port)
    {
        if (port is < 1024 or > 65535)
        {
            return new NodeWizardProbeCheck(
                "local-port",
                "Local port availability",
                NodeWizardValidationSeverity.Error,
                "Configured port is outside the supported range 1024-65535.");
        }

        if (!IsLocalHost(advertisedUri.Host))
        {
            return new NodeWizardProbeCheck(
                "local-port",
                "Local port availability",
                NodeWizardValidationSeverity.Info,
                $"Remote host '{advertisedUri.Host}' cannot be validated for local port binding from this admin session.");
        }

        if (_portProbe.TryBindLocalPort(port, out var errorMessage))
        {
            return new NodeWizardProbeCheck(
                "local-port",
                "Local port availability",
                NodeWizardValidationSeverity.Info,
                $"Port {port} is currently free on the local machine.");
        }

        return new NodeWizardProbeCheck(
            "local-port",
            "Local port availability",
            NodeWizardValidationSeverity.Error,
            $"Port {port} appears to be in use locally. {errorMessage}");
    }

    private async Task<NodeWizardProbeCheck> ProbeHealthEndpointAsync(
        Uri endpoint,
        string key,
        string title,
        bool failWhenUnavailable,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            using var response = await _httpClient.SendAsync(request, ct).ConfigureAwait(false);
            var latencyMs = sw.Elapsed.TotalMilliseconds;

            if (!response.IsSuccessStatusCode)
            {
                return new NodeWizardProbeCheck(
                    key,
                    title,
                    failWhenUnavailable ? NodeWizardValidationSeverity.Error : NodeWizardValidationSeverity.Warning,
                    $"{endpoint} returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).",
                    latencyMs);
            }

            var payload = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var healthStatus = TryReadHealthStatus(payload);

            var severity = healthStatus switch
            {
                "Unhealthy" => failWhenUnavailable ? NodeWizardValidationSeverity.Error : NodeWizardValidationSeverity.Warning,
                "Warning" => NodeWizardValidationSeverity.Warning,
                _ when latencyMs > 500 => failWhenUnavailable ? NodeWizardValidationSeverity.Error : NodeWizardValidationSeverity.Warning,
                _ when latencyMs > 100 => NodeWizardValidationSeverity.Warning,
                _ => NodeWizardValidationSeverity.Info,
            };

            var message = healthStatus switch
            {
                "Unhealthy" => $"{endpoint} responded unhealthy in {latencyMs:F0} ms.",
                "Warning" => $"{endpoint} responded with warning status in {latencyMs:F0} ms.",
                _ when latencyMs > 500 => $"{endpoint} responded, but latency is high at {latencyMs:F0} ms.",
                _ when latencyMs > 100 => $"{endpoint} responded, but latency is elevated at {latencyMs:F0} ms.",
                _ => $"{endpoint} responded healthy in {latencyMs:F0} ms.",
            };

            return new NodeWizardProbeCheck(key, title, severity, message, latencyMs);
        }
        catch (Exception ex)
        {
            return new NodeWizardProbeCheck(
                key,
                title,
                failWhenUnavailable ? NodeWizardValidationSeverity.Error : NodeWizardValidationSeverity.Warning,
                $"{endpoint} could not be reached. {ex.Message}");
        }
    }

    private static Uri BuildHealthUri(Uri baseUri)
        => new(baseUri, "/health");

    private static bool IsLocalHost(string host)
    {
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        return IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);
    }

    private static string? NormalizeProvider(string? provider)
        => string.IsNullOrWhiteSpace(provider) ? null : provider.Trim().ToLowerInvariant();

    private static string? TryReadHealthStatus(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(payload);
            if (doc.RootElement.TryGetProperty("status", out var statusElement)
                && statusElement.ValueKind == JsonValueKind.String)
            {
                return statusElement.GetString();
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }

    private sealed class NodeInfoProbePayload
    {
        public string? Version { get; set; }
        public DateTimeOffset? ServerUtc { get; set; }
    }

    private sealed class NodeWizardPortProbe : INodeWizardPortProbe
    {
        public bool TryBindLocalPort(int port, out string? errorMessage)
        {
            TcpListener? listener = null;
            try
            {
                listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
                errorMessage = null;
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
            finally
            {
                listener?.Stop();
            }
        }
    }

    private sealed class NodeWizardNetworkProbe : INodeWizardNetworkProbe
    {
        public async Task<NodeWizardHostResolutionResult> ResolveHostAsync(string host, CancellationToken ct)
        {
            try
            {
                var addresses = await Dns.GetHostAddressesAsync(host).WaitAsync(ct).ConfigureAwait(false);
                return addresses.Length > 0
                    ? new NodeWizardHostResolutionResult(true, addresses.Length)
                    : new NodeWizardHostResolutionResult(false, 0, "No addresses were returned.");
            }
            catch (Exception ex)
            {
                return new NodeWizardHostResolutionResult(false, 0, ex.Message);
            }
        }

        public async Task<NodeWizardTcpProbeResult> ProbeTcpAsync(string host, int port, CancellationToken ct)
        {
            using var client = new TcpClient();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(3));

            try
            {
                await client.ConnectAsync(host, port, timeoutCts.Token).ConfigureAwait(false);
                return new NodeWizardTcpProbeResult(NodeWizardTcpProbeOutcome.Connected);
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionRefused)
            {
                return new NodeWizardTcpProbeResult(NodeWizardTcpProbeOutcome.Refused, ex.Message);
            }
            catch (SocketException ex) when (ex.SocketErrorCode is SocketError.HostUnreachable or SocketError.NetworkUnreachable or SocketError.TimedOut)
            {
                return new NodeWizardTcpProbeResult(NodeWizardTcpProbeOutcome.Unreachable, ex.Message);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return new NodeWizardTcpProbeResult(NodeWizardTcpProbeOutcome.TimedOut, "The TCP probe timed out.");
            }
            catch (Exception ex)
            {
                return new NodeWizardTcpProbeResult(NodeWizardTcpProbeOutcome.Failed, ex.Message);
            }
        }
    }

    private sealed class NodeWizardPingProbe : INodeWizardPingProbe
    {
        public async Task<NodeWizardPingProbeResult> PingAsync(string host, CancellationToken ct)
        {
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(host, 1000).WaitAsync(ct).ConfigureAwait(false);
                return reply.Status switch
                {
                    IPStatus.Success => new NodeWizardPingProbeResult(
                        NodeWizardPingProbeOutcome.Success,
                        reply.RoundtripTime),
                    IPStatus.TimedOut => new NodeWizardPingProbeResult(
                        NodeWizardPingProbeOutcome.TimedOut,
                        ErrorMessage: "The ICMP request timed out."),
                    IPStatus.DestinationHostUnreachable or IPStatus.DestinationNetworkUnreachable => new NodeWizardPingProbeResult(
                        NodeWizardPingProbeOutcome.Unreachable,
                        ErrorMessage: reply.Status.ToString()),
                    _ => new NodeWizardPingProbeResult(
                        NodeWizardPingProbeOutcome.Unsupported,
                        ErrorMessage: reply.Status.ToString()),
                };
            }
            catch (PingException ex)
            {
                return new NodeWizardPingProbeResult(NodeWizardPingProbeOutcome.Failed, ErrorMessage: ex.Message);
            }
            catch (Exception ex) when (ex is NotSupportedException or PlatformNotSupportedException)
            {
                return new NodeWizardPingProbeResult(NodeWizardPingProbeOutcome.Unsupported, ErrorMessage: ex.Message);
            }
        }
    }
}