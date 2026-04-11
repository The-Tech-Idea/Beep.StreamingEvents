using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Connectors.BuiltIn;

/// <summary>
/// Sink connector that POSTs batches of records to a webhook URL.
/// <para>Properties:</para>
/// <list type="bullet">
///   <item><c>http.url</c> — Target webhook URL (required)</item>
///   <item><c>http.method</c> — HTTP method (default: POST)</item>
///   <item><c>http.headers</c> — Semicolon-separated headers, e.g. "Authorization=Bearer tok;X-Custom=val"</item>
///   <item><c>http.content.type</c> — Content-Type header (default: application/json)</item>
///   <item><c>http.timeout.ms</c> — Request timeout (default: 30000)</item>
///   <item><c>batch.mode</c> — "array" sends all records as JSON array; "individual" sends one request per record (default: array)</item>
/// </list>
/// </summary>
[Connector("HttpWebhookSink", "Sink", Description = "POST messages to webhook URLs")]
public sealed class HttpWebhookSinkConnector : ISinkConnector
{
    private readonly HttpClient _httpClient;
    private ConnectorConfig _config;
    private string _url;
    private string _method;
    private string _contentType;
    private bool _individualMode;

    public string Name { get; private set; } = string.Empty;
    public string Type => "HttpWebhookSink";
    public ConnectorStatus Status { get; private set; }

    /// <param name="httpClient">
    /// Shared <see cref="HttpClient"/> injected from DI.
    /// The caller owns the client's lifetime.
    /// </param>
    public HttpWebhookSinkConnector(HttpClient httpClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    public Task InitializeAsync(ConnectorConfig config, CancellationToken ct = default)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        Name = config.ConnectorName;
        _url = config.GetString("http.url")
            ?? throw new ArgumentException("Property 'http.url' is required");
        _method = config.GetString("http.method", "POST").ToUpperInvariant();
        _contentType = config.GetString("http.content.type", "application/json");
        _individualMode = config.GetString("batch.mode", "array")
            .Equals("individual", StringComparison.OrdinalIgnoreCase);

        // Parse custom headers
        var headersStr = config.GetString("http.headers");
        if (!string.IsNullOrWhiteSpace(headersStr))
        {
            foreach (var pair in headersStr.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var idx = pair.IndexOf('=');
                if (idx > 0)
                {
                    var key = pair[..idx].Trim();
                    var val = pair[(idx + 1)..].Trim();
                    _httpClient.DefaultRequestHeaders.TryAddWithoutValidation(key, val);
                }
            }
        }

        Status = ConnectorStatus.Unassigned;
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        Status = ConnectorStatus.Running;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        Status = ConnectorStatus.Stopped;
        return Task.CompletedTask;
    }

    public async Task PutAsync(IReadOnlyList<ConnectorRecord> records, CancellationToken ct = default)
    {
        if (records is null or { Count: 0 }) return;

        if (_individualMode)
        {
            foreach (var record in records)
            {
                var body = record.Value != null ? Encoding.UTF8.GetString(record.Value) : "{}";
                await SendAsync(body, ct).ConfigureAwait(false);
            }
        }
        else
        {
            // Send as JSON array
            var sb = new StringBuilder("[");
            for (int i = 0; i < records.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(records[i].Value != null ? Encoding.UTF8.GetString(records[i].Value) : "null");
            }
            sb.Append(']');
            await SendAsync(sb.ToString(), ct).ConfigureAwait(false);
        }
    }

    public Task FlushAsync(CancellationToken ct = default)
        => Task.CompletedTask; // HTTP sends are immediate

    private async Task SendAsync(string body, CancellationToken ct)
    {
        using var content = new StringContent(body, Encoding.UTF8, _contentType);
        using var request = new HttpRequestMessage(new HttpMethod(_method), _url) { Content = content };
        using var response = await _httpClient.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    public ValueTask DisposeAsync()
    {
        _httpClient?.Dispose();
        return ValueTask.CompletedTask;
    }
}
