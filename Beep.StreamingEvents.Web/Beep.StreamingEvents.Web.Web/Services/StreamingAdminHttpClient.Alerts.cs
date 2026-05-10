using System.Net.Http.Json;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    public Task<OperationResult<IReadOnlyList<AlertRuleDto>>> GetAlertRulesAsync(
        CancellationToken ct = default)
        => GetAsync<IReadOnlyList<AlertRuleDto>>("/api/v1/alerts", ct);

    public Task<OperationResult<AlertRuleDto>> CreateAlertRuleAsync(
        AlertRuleCreateViewModel vm, CancellationToken ct = default)
        => PostAsync<AlertRuleCreateViewModel, AlertRuleDto>("/api/v1/alerts", vm, ct);

    public async Task<OperationResult<AlertRuleDto>> ToggleAlertMuteAsync(
        string ruleId, CancellationToken ct = default)
    {
        try
        {
            var response = await _http.PatchAsync($"/api/v1/alerts/{ruleId}/mute", null, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var err = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return OperationResult<AlertRuleDto>.Fail(
                    string.IsNullOrWhiteSpace(err) ? response.ReasonPhrase ?? "Error" : err,
                    (int)response.StatusCode);
            }
            var data = await response.Content.ReadFromJsonAsync<AlertRuleDto>(ct).ConfigureAwait(false);
            return data is null
                ? OperationResult<AlertRuleDto>.Fail("Empty response", 204)
                : OperationResult<AlertRuleDto>.Ok(data);
        }
        catch (Exception ex)
        {
            return OperationResult<AlertRuleDto>.Fail(ex.Message);
        }
    }
}
