using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Security;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class EncryptionEndpoints
{
    public static IEndpointRouteBuilder MapEncryptionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup($"{ApiRouteConstants.Security}/encryption")
            .WithTags("Encryption");

        // Key management
        group.MapGet("/keys", async (IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.ListEncryptionKeysAsync(ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.Ok(r.Value) : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("ListEncryptionKeys").WithSummary("List all encryption key IDs");

        group.MapPost("/keys/{keyId}", async (string keyId, IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.GenerateEncryptionKeyAsync(keyId, ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.Ok(new { keyId, created = true }) : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("GenerateEncryptionKey").WithSummary("Generate a new encryption key");

        group.MapPost("/keys/{keyId}/rotate", async (string keyId, IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.RotateEncryptionKeyAsync(keyId, ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.Ok(new { keyId, rotated = true }) : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("RotateEncryptionKey").WithSummary("Rotate an encryption key (new version, old preserved)");

        group.MapDelete("/keys/{keyId}", async (string keyId, IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.DeleteEncryptionKeyAsync(keyId, ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.NoContent() : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("DeleteEncryptionKey").WithSummary("Delete an encryption key");

        // Per-topic encryption config
        group.MapGet("/topics/{topic}", async (string topic, IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.GetTopicEncryptionConfigAsync(topic, ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.Ok(r.Value) : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("GetTopicEncryptionConfig").WithSummary("Get encryption config for a topic");

        group.MapPut("/topics/{topic}", async (string topic, TopicEncryptionConfig config, IStreamingAdminService svc, CancellationToken ct) =>
        {
            var r = await svc.SetTopicEncryptionConfigAsync(topic, config, ct).ConfigureAwait(false);
            return r.IsSuccess ? Results.NoContent() : Results.Problem(r.ErrorMessage, statusCode: r.StatusCode);
        }).WithName("SetTopicEncryptionConfig").WithSummary("Set encryption config for a topic");

        return app;
    }
}
