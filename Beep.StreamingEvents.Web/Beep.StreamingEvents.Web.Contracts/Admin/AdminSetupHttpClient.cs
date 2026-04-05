using System.Net.Http.Json;
using Beep.StreamingEvents.Web.Contracts.Admin;

namespace Beep.StreamingEvents.Web.Contracts.Admin;

/// <summary>Typed HTTP client for the setup wizard API endpoints.</summary>
public sealed class AdminSetupHttpClient
{
    private readonly HttpClient _http;
    public AdminSetupHttpClient(HttpClient http) => _http = http;

    public async Task<bool> IsSetupCompleteAsync(CancellationToken ct = default)
    {
        var resp = await _http.GetFromJsonAsync<SetupStatusResponse>("/api/admin/setup/status", ct);
        return resp?.IsComplete ?? false;
    }

    /// <summary>Returns null on success, or an error list on failure.</summary>
    public async Task<string[]?> PostStep1Async(Step1Request dto, CancellationToken ct = default)
        => await PostStepAsync("/api/admin/setup/step1", dto, ct);

    public async Task<string[]?> PostStep2Async(Step2Request dto, CancellationToken ct = default)
        => await PostStepAsync("/api/admin/setup/step2", dto, ct);

    public async Task<string[]?> PostStep3Async(Step3Request dto, CancellationToken ct = default)
        => await PostStepAsync("/api/admin/setup/step3", dto, ct);

    public async Task<string[]?> FinalizeAsync(CancellationToken ct = default)
        => await PostStepAsync("/api/admin/setup/finalize", (object?)null, ct);

    private async Task<string[]?> PostStepAsync<T>(string url, T? body, CancellationToken ct)
    {
        HttpResponseMessage resp = body is null
            ? await _http.PostAsync(url, null, ct)
            : await _http.PostAsJsonAsync(url, body, ct);

        if (resp.IsSuccessStatusCode) return null;

        var err = await resp.Content.ReadFromJsonAsync<SetupValidationError>(ct);
        return err?.Errors ?? ["An unexpected error occurred."];
    }
}
