using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// HTTP client that communicates with remote streaming nodes via their admin endpoints.
    /// <para>
    /// Each remote node exposes:<br/>
    /// <c>GET /info</c>  — returns <see cref="RemoteNodeInfo"/> JSON<br/>
    /// <c>GET /health</c> — returns a lightweight health JSON<br/>
    /// <c>POST /admin/nodes</c> — (leader only) accepts an orphan join request
    /// </para>
    /// </summary>
    public sealed class RemoteNodeClient : IDisposable
    {
        private static readonly JsonSerializerOptions _jsonOpts = new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true,
        };

        private readonly HttpClient _http;
        private bool _disposed;

        /// <summary>
        /// Creates a client with a sensible default timeout (10 s).
        /// The <paramref name="httpClient"/> is optional; if not supplied an internal one is created.
        /// </summary>
        public RemoteNodeClient(HttpClient? httpClient = null)
        {
            _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        }

        // ── Probe ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Probe a remote node by calling <c>GET {url}/info</c>.
        /// </summary>
        /// <param name="url">Base URL of the remote node, e.g. <c>http://node-leader:9091</c>.</param>
        /// <param name="label">Optional label to set on the returned entry.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>
        /// A populated <see cref="RemoteNodeInfo"/> on success, or <see langword="null"/> if the
        /// node could not be reached or returned an unexpected response.
        /// </returns>
        public async Task<RemoteNodeInfo?> ProbeAsync(
            string url,
            string? label = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(url)) throw new ArgumentException("URL required.", nameof(url));

            var normalizedUrl = url.TrimEnd('/');
            var info = await ProbeInfoAsync(normalizedUrl, cancellationToken).ConfigureAwait(false);
            if (info is not null)
            {
                info.Label = label ?? info.Label ?? info.NodeId;
                return info;
            }

            var health = await ProbeHealthAsync(normalizedUrl, cancellationToken).ConfigureAwait(false);
            if (health is not null)
            {
                health.Label = label ?? health.Label ?? health.NodeId;
                return health;
            }

            return null;
        }

        // ── Leader join request ───────────────────────────────────────────────

        /// <summary>
        /// Ask a leader node (at <paramref name="leaderUrl"/>) to register an orphan node.
        /// Calls <c>POST {leaderUrl}/admin/nodes</c>.
        /// </summary>
        /// <param name="leaderUrl">Base URL of the leader node.</param>
        /// <param name="nodeId">ID of the orphan node to register.</param>
        /// <param name="role">Role the orphan node should take on (e.g. <c>Broker</c>).</param>
        /// <param name="orphanUrl">Base URL of the orphan so the leader can probe it later.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>
        /// <see langword="true"/> if the leader accepted the request (HTTP 2xx),
        /// <see langword="false"/> otherwise.
        /// </returns>
        public async Task<bool> RequestAddOrphanAsync(
            string leaderUrl,
            string nodeId,
            string role,
            string orphanUrl,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(leaderUrl)) throw new ArgumentException("Leader URL required.", nameof(leaderUrl));
            if (string.IsNullOrWhiteSpace(nodeId))    throw new ArgumentException("NodeId required.",     nameof(nodeId));

            var endpoint = leaderUrl.TrimEnd('/') + "/admin/nodes";
            var payload  = new { nodeId, role, url = orphanUrl };
            var body     = new StringContent(
                JsonSerializer.Serialize(payload),
                Encoding.UTF8,
                "application/json");

            try
            {
                using var response = await _http.PostAsync(endpoint, body, cancellationToken).ConfigureAwait(false);
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                return false;
            }
        }

        // ── Dispose ───────────────────────────────────────────────────────────

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _http.Dispose();
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static TimeSpan ParseUptimeString(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return TimeSpan.Zero;
            return TimeSpan.TryParse(value, out var ts) ? ts : TimeSpan.Zero;
        }

        private async Task<RemoteNodeInfo?> ProbeInfoAsync(string url,
            CancellationToken cancellationToken)
        {
            var infoUrl = url + "/info";
            try
            {
                using var response = await _http.GetAsync(infoUrl, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return null;

                var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var dto  = JsonSerializer.Deserialize<NodeInfoDto>(json, _jsonOpts);
                if (dto is null || string.IsNullOrWhiteSpace(dto.NodeId)) return null;

                return new RemoteNodeInfo
                {
                    NodeId     = dto.NodeId,
                    Url        = url,
                    Role       = dto.Role       ?? string.Empty,
                    Status     = dto.Status     ?? "Unknown",
                    TopicCount = dto.TopicCount,
                    Uptime     = dto.UptimeTicks > 0
                                     ? TimeSpan.FromTicks(dto.UptimeTicks)
                                     : ParseUptimeString(dto.Uptime),
                    Version    = dto.Version    ?? string.Empty,
                    LeaderUrl  = dto.LeaderUrl,
                    LastProbed = DateTime.UtcNow,
                };
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                return null;
            }
        }

        private async Task<RemoteNodeInfo?> ProbeHealthAsync(string url,
            CancellationToken cancellationToken)
        {
            var healthUrl = url + "/health";
            try
            {
                using var response = await _http.GetAsync(healthUrl, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return null;

                var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var dto  = JsonSerializer.Deserialize<NodeHealthDto>(json, _jsonOpts);
                if (dto is null || string.IsNullOrWhiteSpace(dto.NodeId)) return null;

                return new RemoteNodeInfo
                {
                    NodeId     = dto.NodeId,
                    Url        = url,
                    Role       = dto.Role ?? string.Empty,
                    Status     = dto.Status ?? (dto.Healthy ? "Running" : "Unhealthy"),
                    TopicCount = dto.Topics,
                    Uptime     = ParseUptimeString(dto.Uptime),
                    Version    = string.Empty,
                    LastProbed = DateTime.UtcNow,
                };
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                return null;
            }
        }

        // ── DTO (internal deserialization target) ─────────────────────────────

        private sealed class NodeInfoDto
        {
            public string? NodeId      { get; set; }
            public string? Role        { get; set; }
            public string? Status      { get; set; }
            public bool    IsLeader    { get; set; }
            public int     TopicCount  { get; set; }
            public string? Uptime      { get; set; }
            public long    UptimeTicks { get; set; }
            public string? Version     { get; set; }
            public string? LeaderUrl   { get; set; }
        }

        private sealed class NodeHealthDto
        {
            public string? NodeId { get; set; }
            public string? Role   { get; set; }
            public string? Status { get; set; }
            public string? Uptime { get; set; }
            public int     Topics { get; set; }
            public bool    Healthy { get; set; }
        }
    }
}
