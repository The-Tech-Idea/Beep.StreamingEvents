using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>Webhook notification channel — POSTs a JSON payload to a URL on each alert.</summary>
public sealed class WebhookAlertChannel : IAlertNotificationChannel
{
    private readonly HttpClient _http;
    private readonly string _name;
    private readonly string _webhookUrl;

    /// <inheritdoc />
    public string Name => _name;

    /// <param name="webhookUrl">Target URL for the webhook POST.</param>
    /// <param name="httpClient">
    /// Shared <see cref="HttpClient"/> injected from DI
    /// (e.g. <c>services.AddSingleton&lt;HttpClient&gt;()</c>).
    /// The caller owns the lifetime of the client.
    /// </param>
    /// <param name="name">Optional display name for the channel.</param>
    public WebhookAlertChannel(string webhookUrl, HttpClient httpClient, string name = null)
    {
        _webhookUrl = webhookUrl ?? throw new ArgumentNullException(nameof(webhookUrl));
        _http       = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _name       = string.IsNullOrWhiteSpace(name) ? "Webhook" : name.Trim();
    }

    /// <inheritdoc />
    public async Task NotifyAsync(AlertHistoryEntry alert, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(alert);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        await _http.PostAsync(_webhookUrl, content, ct).ConfigureAwait(false);
    }
}
