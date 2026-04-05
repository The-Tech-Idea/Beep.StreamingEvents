using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.KvObjectStore;

[FeatureState]
public sealed record KvObjectStoreState
{
    public bool                                  IsLoading   { get; init; }
    public bool                                  IsCreating  { get; init; }
    public string?                               Error       { get; init; }
    public IReadOnlyList<KvBucketSummaryDto>?    KvBuckets   { get; init; }
    public KvBucketDetailDto?                    SelectedKv  { get; init; }
    public IReadOnlyList<ObjectBucketSummaryDto>? ObjBuckets  { get; init; }
    public ObjectBucketDetailDto?                SelectedObj { get; init; }
}
