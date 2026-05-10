using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class KvObjectStoreEndpoints
{
    public static IEndpointRouteBuilder MapKvObjectStoreEndpoints(this IEndpointRouteBuilder app)
    {
        var kv = app.MapGroup(ApiRouteConstants.KvStore)
            .WithTags("Key-Value Store");

        var obj = app.MapGroup(ApiRouteConstants.ObjectStore)
            .WithTags("Object Store");

        // ── KV Buckets ──────────────────────────────────────────────────────

        kv.MapGet("", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ListKvBucketsAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ListKvBuckets")
        .WithSummary("List all key-value buckets");

        kv.MapPost("", async (CreateKvBucketViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.CreateKvBucketAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"{ApiRouteConstants.KvStore}/{vm.BucketName}", result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("CreateKvBucket")
        .WithSummary("Create a new key-value bucket backed by a compacted topic");

        kv.MapGet("/{bucketName}", async (string bucketName, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetKvBucketStatusAsync(bucketName, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetKvBucketStatus")
        .WithSummary("Get key counts, revision total, and size for a KV bucket");

        kv.MapDelete("/{bucketName}", async (string bucketName, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteKvBucketAsync(bucketName, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeleteKvBucket")
        .WithSummary("Delete a key-value bucket and its backing topic");

        // ── Object Store Buckets ────────────────────────────────────────────

        obj.MapGet("", async (IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ListObjectBucketsAsync(ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ListObjectBuckets")
        .WithSummary("List all object store buckets");

        obj.MapPost("", async (CreateObjectBucketViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.CreateObjectBucketAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"{ApiRouteConstants.ObjectStore}/{vm.BucketName}", result.Value)
                : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("CreateObjectBucket")
        .WithSummary("Create a new object store bucket (metadata topic + payload store)");

        obj.MapGet("/{bucketName}", async (string bucketName, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.GetObjectBucketStatusAsync(bucketName, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetObjectBucketStatus")
        .WithSummary("Get object count, total size, and chunk stats for a bucket");

        obj.MapDelete("/{bucketName}", async (string bucketName, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.DeleteObjectBucketAsync(bucketName, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("DeleteObjectBucket")
        .WithSummary("Delete an object store bucket and all its data");

        return app;
    }
}
