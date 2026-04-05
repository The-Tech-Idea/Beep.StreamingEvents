using System;
using System.IO;
using TheTechIdea.Beep.StreamandEvents.ObjectStore;

namespace TheTechIdea.Beep.StreamandEvents.Storage;

internal static class BlobObjectStoreFactory
{
    public static IBlobObjectStore Create(
        Func<string, IBeepObjectStore> objectStoreFactory,
        string providerName = "beep-object-store")
    {
        ArgumentNullException.ThrowIfNull(objectStoreFactory);
        return new BeepObjectStoreBlobAdapter(objectStoreFactory, providerName);
    }

    public static IBlobObjectStore CreateFilesystem(string rootPath)
    {
        return new FileSystemObjectStore(rootPath);
    }

    public static IBlobObjectStore CreateTierObjectStore(
        TieredStorageOptions tierOptions,
        IBrokerAdapter broker,
        IEventSerializer serializer,
        IPayloadStore payloadStore)
    {
        ArgumentNullException.ThrowIfNull(tierOptions);
        ArgumentNullException.ThrowIfNull(broker);
        ArgumentNullException.ThrowIfNull(serializer);
        ArgumentNullException.ThrowIfNull(payloadStore);

        var providerName = NormalizeProviderName(tierOptions.ObjectStoreProviderName);

        return providerName switch
        {
            "beep" or "objectstore" or "beepobjectstore" => Create(bucket =>
                BeepObjectStoreFactory.Create(
                    broker,
                    serializer,
                    payloadStore,
                    new ObjectBucketConfig
                    {
                        BucketName = bucket,
                        DefaultChunkSizeBytes = 128 * 1024,
                    }),
                providerName: "beep-object-store"),
            "filesystem" => CreateFilesystem(GetTierRootPath(tierOptions)),
            _ => throw new NotSupportedException(
                $"Tier object store provider '{providerName}' is not supported by the shared host bootstrap."),
        };
    }

    public static string NormalizeProviderName(string? providerName, string fallback = "filesystem")
    {
        if (string.IsNullOrWhiteSpace(providerName))
            return fallback;

        var normalized = providerName.Trim().ToLowerInvariant();
        return normalized switch
        {
            "file" => "filesystem",
            _ => normalized,
        };
    }

    public static string GetTierRootPath(TieredStorageOptions? tierOptions)
    {
        if (!string.IsNullOrWhiteSpace(tierOptions?.ObjectStoreBasePath))
            return tierOptions.ObjectStoreBasePath;

        return Path.Combine(AppContext.BaseDirectory, "tier-objects");
    }
}