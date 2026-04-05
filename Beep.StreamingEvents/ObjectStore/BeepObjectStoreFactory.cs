using System;
using TheTechIdea.Beep.StreamandEvents.Storage;

namespace TheTechIdea.Beep.StreamandEvents.ObjectStore;

/// <summary>
/// Canonical creation helpers for the product-facing <see cref="IBeepObjectStore"/> API.
/// This keeps callers off concrete implementations and makes the bidirectional adapter
/// story explicit when object storage is backed by a lower-level blob provider.
/// <para>
/// <b>R3-P4-04 Rule F-1:</b> All new <see cref="IBeepObjectStore"/> instances MUST be
/// created through this factory. Direct <c>new BeepObjectStore(…)</c> or
/// <c>new BlobObjectStoreBeepAdapter(…)</c> outside this factory is forbidden.
/// </para>
/// </summary>
public static class BeepObjectStoreFactory
{
    public static IBeepObjectStore Create(
        IBrokerAdapter broker,
        IEventSerializer serializer,
        IPayloadStore payloadStore,
        ObjectBucketConfig config)
    {
        return new BeepObjectStore(broker, serializer, payloadStore, config);
    }

    public static IBeepObjectStore Create(IBlobObjectStore blobObjectStore, ObjectBucketConfig config)
    {
        return new BlobObjectStoreBeepAdapter(blobObjectStore, config);
    }
}