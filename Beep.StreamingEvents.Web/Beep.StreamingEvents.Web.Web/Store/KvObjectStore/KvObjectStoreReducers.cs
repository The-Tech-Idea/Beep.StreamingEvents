using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.KvObjectStore;

public static class KvObjectStoreReducers
{
    // ── KV ──────────────────────────────────────────────────────────────────
    [ReducerMethod(typeof(LoadKvBucketsAction))]
    public static KvObjectStoreState OnLoadKv(KvObjectStoreState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static KvObjectStoreState OnLoadKvSuccess(KvObjectStoreState state, LoadKvBucketsSuccessAction action) =>
        state with { IsLoading = false, KvBuckets = action.Items };

    [ReducerMethod]
    public static KvObjectStoreState OnLoadKvFailed(KvObjectStoreState state, LoadKvBucketsFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(CreateKvBucketAction))]
    public static KvObjectStoreState OnCreateKv(KvObjectStoreState state) =>
        state with { IsCreating = true, Error = null };

    [ReducerMethod]
    public static KvObjectStoreState OnCreateKvSuccess(KvObjectStoreState state, CreateKvBucketSuccessAction action) =>
        state with { IsCreating = false, SelectedKv = action.Bucket };

    [ReducerMethod]
    public static KvObjectStoreState OnCreateKvFailed(KvObjectStoreState state, CreateKvBucketFailedAction action) =>
        state with { IsCreating = false, Error = action.Error };

    [ReducerMethod(typeof(LoadKvBucketDetailAction))]
    public static KvObjectStoreState OnLoadKvDetail(KvObjectStoreState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static KvObjectStoreState OnLoadKvDetailSuccess(KvObjectStoreState state, LoadKvBucketDetailSuccessAction action) =>
        state with { IsLoading = false, SelectedKv = action.Bucket };

    [ReducerMethod]
    public static KvObjectStoreState OnLoadKvDetailFailed(KvObjectStoreState state, LoadKvBucketDetailFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static KvObjectStoreState OnDeleteKvSuccess(KvObjectStoreState state, DeleteKvBucketSuccessAction action) =>
        state with { KvBuckets = state.KvBuckets?.Where(b => b.BucketName != action.BucketName).ToList() };

    [ReducerMethod]
    public static KvObjectStoreState OnDeleteKvFailed(KvObjectStoreState state, DeleteKvBucketFailedAction action) =>
        state with { Error = action.Error };

    // ── Object ──────────────────────────────────────────────────────────────
    [ReducerMethod(typeof(LoadObjectBucketsAction))]
    public static KvObjectStoreState OnLoadObj(KvObjectStoreState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static KvObjectStoreState OnLoadObjSuccess(KvObjectStoreState state, LoadObjectBucketsSuccessAction action) =>
        state with { IsLoading = false, ObjBuckets = action.Items };

    [ReducerMethod]
    public static KvObjectStoreState OnLoadObjFailed(KvObjectStoreState state, LoadObjectBucketsFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod(typeof(CreateObjectBucketAction))]
    public static KvObjectStoreState OnCreateObj(KvObjectStoreState state) =>
        state with { IsCreating = true, Error = null };

    [ReducerMethod]
    public static KvObjectStoreState OnCreateObjSuccess(KvObjectStoreState state, CreateObjectBucketSuccessAction action) =>
        state with { IsCreating = false, SelectedObj = action.Bucket };

    [ReducerMethod]
    public static KvObjectStoreState OnCreateObjFailed(KvObjectStoreState state, CreateObjectBucketFailedAction action) =>
        state with { IsCreating = false, Error = action.Error };

    [ReducerMethod(typeof(LoadObjectBucketDetailAction))]
    public static KvObjectStoreState OnLoadObjDetail(KvObjectStoreState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static KvObjectStoreState OnLoadObjDetailSuccess(KvObjectStoreState state, LoadObjectBucketDetailSuccessAction action) =>
        state with { IsLoading = false, SelectedObj = action.Bucket };

    [ReducerMethod]
    public static KvObjectStoreState OnLoadObjDetailFailed(KvObjectStoreState state, LoadObjectBucketDetailFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static KvObjectStoreState OnDeleteObjSuccess(KvObjectStoreState state, DeleteObjectBucketSuccessAction action) =>
        state with { ObjBuckets = state.ObjBuckets?.Where(b => b.BucketName != action.BucketName).ToList() };

    [ReducerMethod]
    public static KvObjectStoreState OnDeleteObjFailed(KvObjectStoreState state, DeleteObjectBucketFailedAction action) =>
        state with { Error = action.Error };
}
