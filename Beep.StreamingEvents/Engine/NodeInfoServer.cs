using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Lightweight HTTP admin server embedded inside a streaming node.
    /// Exposes three endpoints:
    /// <list type="bullet">
    ///   <item><description><c>GET /info</c> — node identity and runtime stats</description></item>
    ///   <item><description><c>GET /health</c> — health JSON compatible with liveness/readiness probes</description></item>
    ///   <item><description><c>POST /admin/nodes</c> — (leader only) accepts an orphan join request via a
    ///     controller-provided join handler and returns the accepted incarnation</description></item>
    /// </list>
    /// </summary>
    public sealed class NodeInfoServer : IAsyncDisposable
    {
        private static readonly JsonSerializerOptions _jsonOpts = new()
        {
            PropertyNamingPolicy        = JsonNamingPolicy.CamelCase,
            WriteIndented               = false,
        };

        private readonly BeepStreamingNode _node;
        private readonly INodeRegistry     _registry;
        private readonly Func<NodeSpec, CancellationToken, Task<NodeJoinAcceptance>>? _acceptJoinAsync;

        private HttpListener? _listener;
        private CancellationTokenSource? _cts;
        private Task? _loopTask;
        private bool _disposed;

        /// <summary>
        /// <c>true</c> once <see cref="StartAsync"/> successfully binds the port.
        /// <c>false</c> when the port was unavailable — node still runs, but
        /// <c>/info</c> and <c>/health</c> endpoints are not served.
        /// </summary>
        public bool IsListening => _listener is not null;

        // Version string shown in /info response
        private static readonly string _version =
            typeof(NodeInfoServer).Assembly.GetName().Version?.ToString() ?? "1.0.0";

        /// <summary>Port the server is currently listening on.  0 if not started.</summary>
        public int Port { get; private set; }

        public NodeInfoServer(
            BeepStreamingNode node,
            INodeRegistry registry,
            Func<NodeSpec, CancellationToken, Task<NodeJoinAcceptance>>? acceptJoinAsync = null)
        {
            _node     = node     ?? throw new ArgumentNullException(nameof(node));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _acceptJoinAsync = acceptJoinAsync;
        }

        // ── Lifecycle ─────────────────────────────────────────────────────────

        /// <summary>Start the HTTP listener on <paramref name="port"/>.</summary>
        public Task StartAsync(int port, CancellationToken externalCt = default)
            => StartAsync(port, "localhost", externalCt);

        /// <summary>
        /// Start the HTTP listener on <paramref name="port"/> bound to <paramref name="listenHost"/>.
        /// Use <c>localhost</c> for local-only demo/dev access, or <c>+</c>/<c>*</c> only when the
        /// process has a matching URL ACL reservation.
        /// </summary>
        public async Task StartAsync(int port, string? listenHost, CancellationToken externalCt = default)
        {
            if (_listener is not null) return;

            Port = port;

            // Retry a few times with a short delay to handle the window where a previous
            // process is still releasing the port (Win32 error 32 = ERROR_SHARING_VIOLATION).
            const int maxAttempts = 5;
            const int retryDelayMs = 1500;
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                var listener = new HttpListener();
                listener.Prefixes.Add(BuildPrefix(port, listenHost));
                try
                {
                    listener.Start();
                    _listener = listener;
                    break;
                }
                catch (System.Net.HttpListenerException ex) when (ex.ErrorCode == 32 && attempt < maxAttempts)
                {
                    listener.Close();
                    Console.Error.WriteLine(
                        $"[NodeInfoServer] Port {port} still in use (attempt {attempt}/{maxAttempts}). " +
                        $"Retrying in {retryDelayMs} ms…");
                    await Task.Delay(retryDelayMs, externalCt).ConfigureAwait(false);
                }
                catch (System.Net.HttpListenerException ex)
                {
                    listener.Close();
                    // Port is permanently unavailable (e.g. zombie process from a prior run).
                    // Degrade gracefully: the node continues but /info and /health are not served.
                    Port = 0;
                    Console.Error.WriteLine(
                        $"[NodeInfoServer] WARNING: Could not bind to port {port} after {maxAttempts} attempts. " +
                        $"Node info/health endpoints will be UNAVAILABLE this session. " +
                        $"(Win32 error {ex.ErrorCode}: {ex.Message}) " +
                        $"Tip: kill the owner of port {port} and restart to restore endpoints.");
                    return;
                }
            }

            _cts      = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
            _loopTask = RunLoopAsync(_cts.Token);
        }

        /// <summary>Stop the listener and wait for the processing loop to exit.</summary>
        public async Task StopAsync()
        {
            var listener = _listener;
            var cts      = _cts;
            var loopTask = _loopTask;

            _listener = null;
            _cts      = null;
            _loopTask = null;
            Port      = 0;

            if (listener is null)
            {
                cts?.Dispose();
                return;
            }

            cts?.Cancel();

            try
            {
                if (listener.IsListening)
                    listener.Stop();
            }
            catch (ObjectDisposedException) { }
            catch (HttpListenerException) { }
            catch (InvalidOperationException) { }

            if (loopTask is not null)
            {
                try
                {
                    await loopTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
            }

            try
            {
                listener.Close();
            }
            catch (ObjectDisposedException) { }
            catch (HttpListenerException) { }
            catch (InvalidOperationException) { }

            cts?.Dispose();
        }

        // ── Main loop ─────────────────────────────────────────────────────────

        private async Task RunLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = await _listener!.GetContextAsync().ConfigureAwait(false);
                }
                catch (HttpListenerException)
                {
                    break; // listener stopped
                }
                catch (ObjectDisposedException)
                {
                    break;
                }

                // Handle each request on its own task so the loop stays responsive
                _ = Task.Run(() => HandleAsync(ctx, ct), ct);
            }
        }

        private static string BuildPrefix(int port, string? listenHost)
        {
            var host = string.IsNullOrWhiteSpace(listenHost) ? "localhost" : listenHost.Trim();
            return $"http://{host}:{port}/";
        }

        private async Task HandleAsync(HttpListenerContext ctx, CancellationToken ct)
        {
            var req  = ctx.Request;
            var resp = ctx.Response;

            try
            {
                var path   = req.Url?.AbsolutePath.TrimEnd('/').ToLowerInvariant() ?? "/";
                var method = req.HttpMethod.ToUpperInvariant();

                if (method == "GET" && path is "/info" or "")
                {
                    await WriteJsonAsync(resp, BuildInfoPayload(), ct).ConfigureAwait(false);
                }
                else if (method == "GET" && path == "/health")
                {
                    await WriteJsonAsync(resp, BuildHealthPayload(), ct).ConfigureAwait(false);
                }
                else if (method == "POST" && path == "/admin/nodes")
                {
                    await HandleAddNodeAsync(req, resp, ct).ConfigureAwait(false);
                }
                else
                {
                    resp.StatusCode = 404;
                    resp.Close();
                }
            }
            catch (Exception ex)
            {
                try
                {
                    resp.StatusCode = 500;
                    await WriteJsonAsync(resp, new { error = ex.Message }, ct).ConfigureAwait(false);
                }
                catch { /* best effort */ }
            }
        }

        // ── Handler: GET /info ────────────────────────────────────────────────

        private object BuildInfoPayload()
        {
            var health = _node.GetHealth();
            return new
            {
                nodeId     = _node.NodeId,
                clusterId  = _node.ClusterId,
                membershipState = _node.MembershipState.ToString(),
                incarnation = _node.Incarnation,
                role       = _node.Role.ToString(),
                status     = _node.Status.ToString(),
                isLeader   = _node.Role == NodeRole.ControllerBroker || _node.Role == NodeRole.Controller,
                topicCount = health.TopicCount,
                uptime     = health.Uptime.ToString(@"d\.hh\:mm\:ss"),
                uptimeTicks= health.Uptime.Ticks,
                serverUtc  = DateTimeOffset.UtcNow,
                version    = _version,
            };
        }

        // ── Handler: GET /health ──────────────────────────────────────────────

        private object BuildHealthPayload()
        {
            var health  = _node.GetHealth();
            var isAlive = _node.Status == NodeStatus.Running;
            return new
            {
                nodeId  = _node.NodeId,
                clusterId = _node.ClusterId,
                membershipState = _node.MembershipState.ToString(),
                incarnation = _node.Incarnation,
                role = _node.Role.ToString(),
                status  = _node.Status.ToString(),
                healthy = isAlive,
                uptime  = health.Uptime.ToString(@"d\.hh\:mm\:ss"),
                topics  = health.TopicCount,
                checks  = new[]
                {
                    new { name = "node-status", healthy = isAlive, message = _node.Status.ToString() },
                    new { name = "topics",   healthy = true,    message = $"{health.TopicCount} topics" },
                }
            };
        }

        // ── Handler: POST /admin/nodes ────────────────────────────────────────

        private async Task HandleAddNodeAsync(
            HttpListenerRequest  req,
            HttpListenerResponse resp,
            CancellationToken    ct)
        {
            // Only leaders accept join requests
            var isLeader = _node.Role == NodeRole.ControllerBroker || _node.Role == NodeRole.Controller;
            if (!isLeader)
            {
                resp.StatusCode = 403;
                await WriteJsonAsync(resp, new { error = "Only a leader can accept node join requests." }, ct)
                    .ConfigureAwait(false);
                return;
            }

            string body;
            using (var reader = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8))
                body = await reader.ReadToEndAsync(ct).ConfigureAwait(false);

            JoinRequest? joinReq = null;
            try
            {
                joinReq = JsonSerializer.Deserialize<JoinRequest>(body, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                });
            }
            catch (JsonException) { /* handled below */ }

            if (joinReq is null || string.IsNullOrWhiteSpace(joinReq.NodeId))
            {
                resp.StatusCode = 400;
                await WriteJsonAsync(resp, new { error = "Request body must include nodeId." }, ct)
                    .ConfigureAwait(false);
                return;
            }

            if (_acceptJoinAsync is null)
            {
                resp.StatusCode = 503;
                await WriteJsonAsync(resp, new { error = "Cluster membership handler is not configured for orphan joins." }, ct)
                    .ConfigureAwait(false);
                return;
            }

            var requestedNode = new NodeSpec
            {
                NodeId = joinReq.NodeId,
                ClusterId = joinReq.ClusterId ?? _node.ClusterId,
                AdvertisedEndpoint = joinReq.Url ?? string.Empty,
                Role = joinReq.Role ?? NodeRole.Broker.ToString(),
                Label = joinReq.NodeId,
                LeaderUrl = $"http://localhost:{Port}",
            };

            var acceptance = await _acceptJoinAsync(requestedNode, ct).ConfigureAwait(false);
            if (!acceptance.Accepted)
            {
                resp.StatusCode = 409;
                await WriteJsonAsync(resp, acceptance, ct).ConfigureAwait(false);
                return;
            }

            _registry.Register(new RemoteNodeInfo
            {
                NodeId = acceptance.NodeId,
                ClusterId = acceptance.ClusterId,
                Url = requestedNode.AdvertisedEndpoint,
                Role = string.IsNullOrWhiteSpace(acceptance.Role) ? requestedNode.Role : acceptance.Role,
                Status = "Joining",
                MembershipState = acceptance.MembershipState,
                Incarnation = acceptance.Incarnation,
                LeaderUrl = acceptance.LeaderUrl ?? $"http://localhost:{Port}",
                Label = requestedNode.Label ?? requestedNode.NodeId,
                RegisteredAt = DateTime.UtcNow,
                LastProbed = DateTime.UtcNow,
            });

            resp.StatusCode = 200;
            acceptance.LeaderNodeId ??= _node.NodeId;
            acceptance.LeaderUrl ??= $"http://localhost:{Port}";
            await WriteJsonAsync(resp, acceptance, ct)
                .ConfigureAwait(false);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static async Task WriteJsonAsync(HttpListenerResponse resp, object payload, CancellationToken ct)
        {
            var json  = JsonSerializer.Serialize(payload, _jsonOpts);
            var bytes = Encoding.UTF8.GetBytes(json);
            resp.ContentType     = "application/json; charset=utf-8";
            resp.ContentLength64 = bytes.Length;
            resp.StatusCode      = resp.StatusCode == 0 ? 200 : resp.StatusCode;
            await resp.OutputStream.WriteAsync(bytes.AsMemory(), ct).ConfigureAwait(false);
            resp.Close();
        }

        // ── DTOs ──────────────────────────────────────────────────────────────

        private sealed class JoinRequest
        {
            public string? NodeId { get; set; }
            public string? ClusterId { get; set; }
            public string? Role   { get; set; }
            public string? Url    { get; set; }
        }

        // ── IAsyncDisposable ──────────────────────────────────────────────────

        public async ValueTask DisposeAsync()
        {
            if (_disposed) return;
            _disposed = true;
            await StopAsync().ConfigureAwait(false);
        }
    }
}
