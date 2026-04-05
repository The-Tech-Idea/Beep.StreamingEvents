using System;
using System.Collections.Generic;
using System.Globalization;
using TheTechIdea.Beep.StreamandEvents.Storage;

namespace TheTechIdea.Beep.StreamandEvents.ObjectStore;

internal static class ObjectStoreBlobMetadata
{
    public const string ContentTypeMetadataKey = "content-type";
    public const string ChecksumMetadataKey = "beep-sha256";
    public const string CreatedMetadataKey = "beep-created-utc";
    public const string ChunksMetadataKey = "beep-chunks";

    public static IDictionary<string, string> CreateBlobMetadata(
        ObjectMeta meta,
        DateTimeOffset created,
        string checksum,
        int chunks = 1)
    {
        var metadata = CloneUserMetadata(meta?.Headers);
        metadata[ContentTypeMetadataKey] = string.IsNullOrWhiteSpace(meta?.ContentType)
            ? "application/octet-stream"
            : meta.ContentType;
        metadata[CreatedMetadataKey] = created.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
        metadata[ChunksMetadataKey] = chunks.ToString(CultureInfo.InvariantCulture);

        if (!string.IsNullOrWhiteSpace(checksum))
            metadata[ChecksumMetadataKey] = checksum;

        return metadata;
    }

    public static ObjectMeta ToObjectMeta(IDictionary<string, string> metadata)
    {
        var headers = CloneUserMetadata(metadata);

        var contentType = TryGetValue(headers, ContentTypeMetadataKey)
            ?? TryGetValue(headers, "ContentType")
            ?? "application/octet-stream";

        headers.Remove(ContentTypeMetadataKey);
        headers.Remove("ContentType");
        headers.Remove(ChecksumMetadataKey);
        headers.Remove(CreatedMetadataKey);
        headers.Remove(ChunksMetadataKey);

        return new ObjectMeta
        {
            ContentType = contentType,
            Headers = headers,
        };
    }

    public static ObjectInfo ToObjectInfo(BlobObjectInfo item)
    {
        var metadata = item.Metadata is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(item.Metadata, StringComparer.OrdinalIgnoreCase);

        var created = TryGetDateTimeOffset(metadata, CreatedMetadataKey) ?? item.LastModified;
        var chunks = TryGetInt(metadata, ChunksMetadataKey) ?? 1;
        var contentType = TryGetValue(metadata, ContentTypeMetadataKey) ?? "application/octet-stream";
        var checksum = !string.IsNullOrWhiteSpace(item.ContentHash)
            ? item.ContentHash
            : TryGetValue(metadata, ChecksumMetadataKey) ?? string.Empty;

        metadata.Remove(ContentTypeMetadataKey);
        metadata.Remove(ChecksumMetadataKey);
        metadata.Remove(CreatedMetadataKey);
        metadata.Remove(ChunksMetadataKey);

        return CreateObjectInfo(
            item.Key,
            item.SizeBytes,
            checksum,
            contentType,
            metadata,
            created,
            item.LastModified,
            chunks);
    }

    public static BlobObjectInfo ToBlobObjectInfo(ObjectInfo item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var headers = item.Metadata is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(item.Metadata, StringComparer.OrdinalIgnoreCase);

        var metadata = CreateBlobMetadata(
            new ObjectMeta
            {
                ContentType = item.ContentType,
                Headers = headers,
            },
            item.Created,
            item.Checksum,
            item.Chunks);

        return CreateBlobObjectInfo(
            item.Name,
            item.SizeBytes,
            item.Modified,
            metadata as IReadOnlyDictionary<string, string>
                ?? new Dictionary<string, string>(metadata, StringComparer.OrdinalIgnoreCase),
            item.Checksum);
    }

    public static BlobObjectInfo CreateBlobObjectInfo(
        string key,
        long sizeBytes,
        DateTimeOffset lastModified,
        IReadOnlyDictionary<string, string> metadata,
        string contentHash = null)
    {
        var blobMetadata = metadata is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(metadata, StringComparer.OrdinalIgnoreCase);

        var checksum = !string.IsNullOrWhiteSpace(contentHash)
            ? contentHash
            : TryGetValue(blobMetadata, ChecksumMetadataKey) ?? string.Empty;

        return new BlobObjectInfo
        {
            Key = key ?? string.Empty,
            SizeBytes = sizeBytes,
            LastModified = lastModified,
            ContentHash = checksum,
            Metadata = blobMetadata,
        };
    }

    public static ObjectInfo CreateObjectInfo(
        string name,
        long sizeBytes,
        string checksum,
        string contentType,
        IReadOnlyDictionary<string, string> metadata,
        DateTimeOffset created,
        DateTimeOffset modified,
        int chunks = 1)
    {
        return new ObjectInfo
        {
            Name = name,
            SizeBytes = sizeBytes,
            Chunks = chunks,
            Checksum = checksum ?? string.Empty,
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
            Metadata = metadata ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            ChunkIds = Array.Empty<string>(),
            Created = created,
            Modified = modified,
        };
    }

    public static Dictionary<string, string> CloneUserMetadata(IDictionary<string, string> metadata)
    {
        return metadata is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(metadata, StringComparer.OrdinalIgnoreCase);
    }

    private static string TryGetValue(IReadOnlyDictionary<string, string> metadata, string key)
    {
        return metadata.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : null;
    }

    private static DateTimeOffset? TryGetDateTimeOffset(IReadOnlyDictionary<string, string> metadata, string key)
    {
        if (!metadata.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
            return null;

        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed
            : null;
    }

    private static int? TryGetInt(IReadOnlyDictionary<string, string> metadata, string key)
    {
        if (!metadata.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
            return null;

        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }
}