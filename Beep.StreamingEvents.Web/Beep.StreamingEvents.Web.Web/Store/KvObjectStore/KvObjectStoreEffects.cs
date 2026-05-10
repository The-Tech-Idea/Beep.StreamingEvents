using Beep.StreamingEvents.Web.Contracts.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.KvObjectStore;

public sealed class KvObjectStoreEffects(IStreamingAdminClient client)
{
    // ── KV ───────────────────────────────────────────────────────────────────
    [EffectMethod]
    public async Task HandleLoadKv(LoadKvBucketsAction _, IDispatcher dispatcher)
    {
        var result = await client.ListKvBucketsAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadKvBucketsSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadKvBucketsFailedAction(result.ErrorMessage ?? "Failed to load KV buckets"));
    }

    [EffectMethod]
    public async Task HandleCreateKv(CreateKvBucketAction action, IDispatcher dispatcher)
    {
        var result = await client.CreateKvBucketAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
        {
            dispatcher.Dispatch(new CreateKvBucketSuccessAction(result.Value));
            dispatcher.Dispatch(new LoadKvBucketsAction());
        }
        else
            dispatcher.Dispatch(new CreateKvBucketFailedAction(result.ErrorMessage ?? "Failed to create KV bucket"));
    }

    [EffectMethod]
    public async Task HandleLoadKvDetail(LoadKvBucketDetailAction action, IDispatcher dispatcher)
    {
        var result = await client.GetKvBucketStatusAsync(action.BucketName).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadKvBucketDetailSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadKvBucketDetailFailedAction(result.ErrorMessage ?? "Failed to load KV bucket detail"));
    }

    [EffectMethod]
    public async Task HandleDeleteKv(DeleteKvBucketAction action, IDispatcher dispatcher)
    {
        var result = await client.DeleteKvBucketAsync(action.BucketName).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new DeleteKvBucketSuccessAction(action.BucketName));
        else
            dispatcher.Dispatch(new DeleteKvBucketFailedAction(result.ErrorMessage ?? "Failed to delete KV bucket"));
    }

    // ── Objects ──────────────────────────────────────────────────────────────
    [EffectMethod]
    public async Task HandleLoadObj(LoadObjectBucketsAction _, IDispatcher dispatcher)
    {
        var result = await client.ListObjectBucketsAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadObjectBucketsSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadObjectBucketsFailedAction(result.ErrorMessage ?? "Failed to load object buckets"));
    }

    [EffectMethod]
    public async Task HandleCreateObj(CreateObjectBucketAction action, IDispatcher dispatcher)
    {
        var result = await client.CreateObjectBucketAsync(action.Vm).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
        {
            dispatcher.Dispatch(new CreateObjectBucketSuccessAction(result.Value));
            dispatcher.Dispatch(new LoadObjectBucketsAction());
        }
        else
            dispatcher.Dispatch(new CreateObjectBucketFailedAction(result.ErrorMessage ?? "Failed to create object bucket"));
    }

    [EffectMethod]
    public async Task HandleLoadObjDetail(LoadObjectBucketDetailAction action, IDispatcher dispatcher)
    {
        var result = await client.GetObjectBucketStatusAsync(action.BucketName).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadObjectBucketDetailSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadObjectBucketDetailFailedAction(result.ErrorMessage ?? "Failed to load object bucket detail"));
    }

    [EffectMethod]
    public async Task HandleDeleteObj(DeleteObjectBucketAction action, IDispatcher dispatcher)
    {
        var result = await client.DeleteObjectBucketAsync(action.BucketName).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new DeleteObjectBucketSuccessAction(action.BucketName));
        else
            dispatcher.Dispatch(new DeleteObjectBucketFailedAction(result.ErrorMessage ?? "Failed to delete object bucket"));
    }
}
