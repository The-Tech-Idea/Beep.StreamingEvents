using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class AlertEndpoints
{
    public static IEndpointRouteBuilder MapAlertEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Alerts).WithTags("Alerts").WithOpenApi();

        group.MapGet("/", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetAlertRulesAsync(ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetAlertRules")
        .WithSummary("Get all configured alert rules");

        group.MapPost("/", async (AlertRuleCreateViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.CreateAlertRuleAsync(vm, ct);
            return result.IsSuccess
                ? Results.Created($"{ApiRouteConstants.Alerts}/{result.Value!.RuleId}", result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("CreateAlertRule")
        .WithSummary("Create a new alert rule");

        group.MapPatch("/{ruleId}/mute", async (string ruleId, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ToggleAlertMuteAsync(ruleId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ToggleAlertMute")
        .WithSummary("Toggle the muted state of an alert rule");

        return app;
    }
}
