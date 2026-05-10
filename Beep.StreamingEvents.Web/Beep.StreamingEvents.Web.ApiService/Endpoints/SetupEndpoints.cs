using Beep.StreamingEvents.Web.ApiService.Administration.Services;
using Microsoft.AspNetCore.Mvc;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

/// <summary>Minimal-API endpoints for the setup wizard (unauthenticated).</summary>
public static class SetupEndpoints
{
    public static IEndpointRouteBuilder MapSetupEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/setup")
            .WithTags("Admin Setup");

        // GET /api/admin/setup/status
        group.MapGet("/status", async (IAdminSetupService svc, CancellationToken ct) =>
        {
            var complete = await svc.IsSetupCompleteAsync(ct).ConfigureAwait(false);
            return Results.Ok(new { IsComplete = complete });
        });

        // GET /api/admin/setup/summary
        group.MapGet("/summary", async (IAdminSetupService svc, CancellationToken ct) =>
        {
            var summary = await svc.GetSummaryAsync(ct).ConfigureAwait(false);
            return Results.Ok(summary);
        });

        // POST /api/admin/setup/step1
        group.MapPost("/step1", async (
            [FromBody] WizardStep1Dto dto,
            IAdminSetupService svc,
            CancellationToken ct) =>
        {
            var errs = await svc.ApplyStep1Async(dto, ct).ConfigureAwait(false);
            return errs.Length == 0 ? Results.NoContent() : Results.BadRequest(new { Errors = errs });
        });

        // POST /api/admin/setup/step2
        group.MapPost("/step2", async (
            [FromBody] WizardStep2Dto dto,
            IAdminSetupService svc,
            CancellationToken ct) =>
        {
            var errs = await svc.ApplyStep2Async(dto, ct).ConfigureAwait(false);
            return errs.Length == 0 ? Results.NoContent() : Results.BadRequest(new { Errors = errs });
        });

        // POST /api/admin/setup/step3
        group.MapPost("/step3", async (
            [FromBody] WizardStep3Dto dto,
            IAdminSetupService svc,
            CancellationToken ct) =>
        {
            var errs = await svc.ApplyStep3Async(dto, ct).ConfigureAwait(false);
            return errs.Length == 0 ? Results.NoContent() : Results.BadRequest(new { Errors = errs });
        });

        // POST /api/admin/setup/finalize
        group.MapPost("/finalize", async (IAdminSetupService svc, CancellationToken ct) =>
        {
            var errs = await svc.FinalizeSetupAsync(ct).ConfigureAwait(false);
            return errs.Length == 0 ? Results.NoContent() : Results.BadRequest(new { Errors = errs });
        });

        return app;
    }
}
