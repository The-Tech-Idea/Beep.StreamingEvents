using System;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class FileBasedStorageProvider
    {
        private const int MetadataBufferSize = 16 * 1024;

        private static T? ReadJsonDocument<T>(string path, CancellationToken cancellationToken = default)
            => FileJsonDocumentStore.Read<T>(path, cancellationToken: cancellationToken);

        private static void WriteJsonDocumentAtomic<T>(string path, T value, CancellationToken cancellationToken = default)
            => FileJsonDocumentStore.WriteAtomic(path, value, cancellationToken: cancellationToken);
    }
}