using System.Net.Http.Json;
using TheTechIdea.Beep.StreamandEvents.Admin;
using Beep.StreamingEvents.Web.Contracts.Services;

namespace Beep.StreamingEvents.Web.Web.Services;

/// <summary>
/// Typed HTTP client for the streaming-admin API.
/// Base partial: constructor and private HTTP helper methods.
/// </summary>
public sealed partial class StreamingAdminHttpClient : IStreamingAdminClient
{
    private readonly HttpClient _http;

    private const string ApiUnavailableMessage = "Admin API is not reachable. Start Beep.StreamingEvents.Web.ApiService or run the AppHost before opening dashboards and admin pages.";

    private static TResult EmptySuccessResult<TResult>()
    {
        if (typeof(TResult) == typeof(bool))
            return (TResult)(object)true;

        return default!;
    }

    public StreamingAdminHttpClient(HttpClient http)
    {
        _http = http;
    }

    // ── Private helpers ────────────────────────────────────────────────────

    private async Task<OperationResult<T>> GetAsync<T>(string url, CancellationToken ct)
    {
        try
        {
            using var response = await _http.GetAsync(url, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var err = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return OperationResult<T>.Fail(string.IsNullOrWhiteSpace(err) ? response.ReasonPhrase ?? "Error" : err, (int)response.StatusCode);
            }
            var data = await response.Content.ReadFromJsonAsync<T>(ct).ConfigureAwait(false);
            return data is null
                ? OperationResult<T>.Fail("Empty response body", 204)
                : OperationResult<T>.Ok(data);
        }
        catch (Exception ex)
        {
            return OperationResult<T>.Fail(ToErrorMessage(ex));
        }
    }

    private async Task<OperationResult<TResult>> PostAsync<TRequest, TResult>(string url, TRequest body, CancellationToken ct)
    {
        try
        {
            using var response = await _http.PostAsJsonAsync(url, body, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var err = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return OperationResult<TResult>.Fail(string.IsNullOrWhiteSpace(err) ? response.ReasonPhrase ?? "Error" : err, (int)response.StatusCode);
            }

            if (response.Content.Headers.ContentLength is 0 && typeof(TResult) == typeof(bool))
                return OperationResult<TResult>.Ok(EmptySuccessResult<TResult>());

            var data = await response.Content.ReadFromJsonAsync<TResult>(ct).ConfigureAwait(false);
            return data is null
                ? OperationResult<TResult>.Fail("Empty response body", 204)
                : OperationResult<TResult>.Ok(data);
        }
        catch (Exception ex)
        {
            return OperationResult<TResult>.Fail(ToErrorMessage(ex));
        }
    }

    private async Task<OperationResult<bool>> DeleteAsync(string url, CancellationToken ct)
    {
        try
        {
            using var response = await _http.DeleteAsync(url, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var err = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return OperationResult<bool>.Fail(string.IsNullOrWhiteSpace(err) ? response.ReasonPhrase ?? "Error" : err, (int)response.StatusCode);
            }
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            return OperationResult<bool>.Fail(ToErrorMessage(ex));
        }
    }

    private async Task<OperationResult<TResult>> DeleteAsync<TResult>(string url, CancellationToken ct)
    {
        try
        {
            using var response = await _http.DeleteAsync(url, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var err = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return OperationResult<TResult>.Fail(string.IsNullOrWhiteSpace(err) ? response.ReasonPhrase ?? "Error" : err, (int)response.StatusCode);
            }

            if (response.Content.Headers.ContentLength is 0 && typeof(TResult) == typeof(bool))
                return OperationResult<TResult>.Ok(EmptySuccessResult<TResult>());

            var data = await response.Content.ReadFromJsonAsync<TResult>(ct).ConfigureAwait(false);
            return data is null
                ? OperationResult<TResult>.Fail("Empty response body", 204)
                : OperationResult<TResult>.Ok(data);
        }
        catch (Exception ex)
        {
            return OperationResult<TResult>.Fail(ToErrorMessage(ex));
        }
    }

    private async Task<OperationResult<TResult>> PatchAsync<TRequest, TResult>(string url, TRequest body, CancellationToken ct)
    {
        try
        {
            using var response = await _http.PatchAsJsonAsync(url, body, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var err = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return OperationResult<TResult>.Fail(string.IsNullOrWhiteSpace(err) ? response.ReasonPhrase ?? "Error" : err, (int)response.StatusCode);
            }

            if (response.Content.Headers.ContentLength is 0 && typeof(TResult) == typeof(bool))
                return OperationResult<TResult>.Ok(EmptySuccessResult<TResult>());

            var data = await response.Content.ReadFromJsonAsync<TResult>(ct).ConfigureAwait(false);
            return data is null
                ? OperationResult<TResult>.Fail("Empty response body", 204)
                : OperationResult<TResult>.Ok(data);
        }
        catch (Exception ex)
        {
            return OperationResult<TResult>.Fail(ToErrorMessage(ex));
        }
    }

    private async Task<OperationResult<TResult>> PutAsync<TRequest, TResult>(string url, TRequest body, CancellationToken ct)
    {
        try
        {
            using var response = await _http.PutAsJsonAsync(url, body, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var err = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return OperationResult<TResult>.Fail(string.IsNullOrWhiteSpace(err) ? response.ReasonPhrase ?? "Error" : err, (int)response.StatusCode);
            }
            if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
                return OperationResult<TResult>.Ok(EmptySuccessResult<TResult>());
            var data = await response.Content.ReadFromJsonAsync<TResult>(ct).ConfigureAwait(false);
            return data is null
                ? OperationResult<TResult>.Fail("Empty response body", 204)
                : OperationResult<TResult>.Ok(data);
        }
        catch (Exception ex)
        {
            return OperationResult<TResult>.Fail(ToErrorMessage(ex));
        }
    }

    private static string ToErrorMessage(Exception ex)
    {
        if (ex is HttpRequestException or TaskCanceledException)
        {
            var message = ex.Message;
            if (message.Contains("No such host is known", StringComparison.OrdinalIgnoreCase)
                || message.Contains("actively refused", StringComparison.OrdinalIgnoreCase)
                || message.Contains("connection refused", StringComparison.OrdinalIgnoreCase)
                || message.Contains("timed out", StringComparison.OrdinalIgnoreCase))
            {
                return ApiUnavailableMessage;
            }
        }

        return ex.Message;
    }
}
