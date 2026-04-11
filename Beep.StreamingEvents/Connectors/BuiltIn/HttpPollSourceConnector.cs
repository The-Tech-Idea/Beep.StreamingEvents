using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Connectors.BuiltIn;

/// <summary>
/// Source connector that polls a REST API endpoint at a configurable interval.
/// <para>Properties:</para>
/// <list type="bullet">
///   <item><c>http.url</c> — URL to poll (required)</item>
///   <item><c>http.method</c> — HTTP method (default: GET)</item>
///   <item><c>http.headers</c> — Semicolon-separated headers</item>
///   <item><c>http.timeout.ms</c> — Request timeout (default: 30000)</item>
///   <item><c>poll.interval.ms</c> — Interval between polls (default: 10000)</item>
///   <item><c>response.mode</c> — "single" treats entire response as one record; "lines" splits by newlines (default: single)</item>
/// </list>
/// </summary>
[Connector("HttpPollSource", "Source", Description = "Poll REST API endpoints at intervals")]
public sealed class HttpPollSourceConnector : ISourceConnector
{
    private readonly HttpClient _httpClient;
    private ConnectorConfig _config;
    private string _url;
    private string _method;
    private TimeSpan _pollInterval;
    private bool _lineMode;
    private long _pollCount;

    public string Name { get; private set; } = string.Empty;
    public string Type => "HttpPollSource";
    public ConnectorStatus Status { get; private set; }

    /// <param name="httpClient">
    /// Shared <see cref="HttpClient"/> injected from DI.
    /// Configure the desired <see cref="HttpClient.Timeout"/> before registration;
    /// it may be overridden per-connector via the <c>http.timeout.ms</c> config property
    /// if supported by the host.
    /// The caller owns the client's lifetime.
    /// </param>
    public HttpPollSourceConnector(HttpClient httpClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    public Task InitializeAsync(ConnectorConfig config, CancellationToken ct = default)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        Name = config.ConnectorName;
        _url = config.GetString("http.url")
            ?? throw new ArgumentException("Property 'http.url' is required");
        _method = config.GetString("http.method", "GET").ToUpperInvariant();
        _pollInterval = config.GetTimeSpan("poll.interval.ms", TimeSpan.FromSeconds(10));
        _lineMode = config.GetString("response.mode", "single")
            .Equals("lines", StringComparison.OrdinalIgnoreCase);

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

    public async IAsyncEnumerable<ConnectorRecord> PollAsync(
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(new HttpMethod(_method), _url);
        using var response = await _httpClient.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var pollId = Interlocked.Increment(ref _pollCount);

        if (_lineMode)
        {
            var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                yield return new ConnectorRecord
                {
                    Key = $"poll-{pollId}-line-{i}",
                    Value = System.Text.Encoding.UTF8.GetBytes(lines[i]),
                    Timestamp = DateTimeOffset.UtcNow,
                    SourcePartition = "0",
                    SourceOffset = $"{pollId}:{i}",
                };
            }
        }
        else
        {
            var bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            yield return new ConnectorRecord
            {
                Key = $"poll-{pollId}",
                Value = bytes,
                Timestamp = DateTimeOffset.UtcNow,
                SourcePartition = "0",
                SourceOffset = pollId.ToString(),
            };
        }

        // Wait for next poll interval
        await Task.Delay(_pollInterval, ct).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync()
    {
        _httpClient?.Dispose();
        return ValueTask.CompletedTask;
    }
}
