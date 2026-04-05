using System.Net;
using System.Text;
using System.Text.Json;
using TheTechIdea.Beep.StreamandEvents.Health;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Services;

/// <summary>
/// Minimal HTTP server exposing /metrics (Prometheus) and /health (JSON) endpoints.
/// Uses <see cref="HttpListener"/> with no ASP.NET dependency.
/// </summary>
public sealed class HttpMetricsServer : IDisposable
{
    private readonly IMetricsCollector          _metrics;
    private readonly PrometheusExporter        _exporter;
    private readonly IEnumerable<IHealthContributor> _contributors;
    private HttpListener?                      _listener;

    public HttpMetricsServer(
        IMetricsCollector           metrics,
        PrometheusExporter         exporter,
        IEnumerable<IHealthContributor> contributors)
    {
        _metrics      = metrics;
        _exporter     = exporter;
        _contributors = contributors;
    }

    public async Task StartAsync(int port, CancellationToken ct)
    {
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://+:{port}/");
        _listener.Start();

        System.Console.Error.WriteLine($"[metrics] Listening on http://localhost:{port}/metrics and /health");

        while (!ct.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync().WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
            catch { break; }

            _ = Task.Run(() => HandleAsync(ctx, ct), ct);
        }
    }

    private async Task HandleAsync(HttpListenerContext ctx, CancellationToken ct)
    {
        try
        {
            var path = ctx.Request.Url?.AbsolutePath ?? "/";
            if (path == "/metrics")
            {
                var snap = await _metrics.CollectAsync(ct).ConfigureAwait(false);
                var body = _exporter.Export(snap);
                await Respond(ctx, 200, "text/plain; version=0.0.4; charset=utf-8", body, ct).ConfigureAwait(false);
            }
            else if (path == "/health")
            {
                var results = new List<object>();
                foreach (var c in _contributors)
                {
                    var r = await c.CheckAsync(ct).ConfigureAwait(false);
                    results.Add(new { name = c.Name, status = r.Status.ToString(), detail = r.Detail });
                }
                var overall = results.Cast<dynamic>().Any(r => r.status == "Unhealthy") ? "Unhealthy"
                            : results.Cast<dynamic>().Any(r => r.status == "Warning")   ? "Warning"
                            : "Healthy";
                var body = JsonSerializer.Serialize(new { status = overall, checks = results });
                await Respond(ctx, 200, "application/json", body, ct).ConfigureAwait(false);
            }
            else
            {
                await Respond(ctx, 404, "text/plain", "Not Found", ct).ConfigureAwait(false);
            }
        }
        catch { /* swallow per-request errors */ }
    }

    private static async Task Respond(HttpListenerContext ctx, int statusCode, string contentType, string body, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        ctx.Response.StatusCode = statusCode;
        ctx.Response.ContentType = contentType;
        ctx.Response.ContentLength64 = bytes.Length;
        await ctx.Response.OutputStream.WriteAsync(bytes, ct).ConfigureAwait(false);
        ctx.Response.Close();
    }

    public void Dispose() => _listener?.Stop();
}
