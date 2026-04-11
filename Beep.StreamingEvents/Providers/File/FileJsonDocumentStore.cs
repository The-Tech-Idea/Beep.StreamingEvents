using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    internal static class FileJsonDocumentStore
    {
        private const int BufferSize = 16 * 1024;

        internal static T? Read<T>(string path, JsonSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var stream = OpenReader(path);
            return JsonSerializer.Deserialize<T>(stream, options);
        }

        internal static async Task<T?> ReadAsync<T>(string path, JsonSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await using var stream = OpenReader(path);
            return await JsonSerializer.DeserializeAsync<T>(stream, options, cancellationToken).ConfigureAwait(false);
        }

        internal static void WriteAtomic<T>(string path, T value, JsonSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureDirectory(path);

            var tempPath = GetTempPath(path);
            try
            {
                using (var stream = OpenWriter(tempPath))
                {
                    JsonSerializer.Serialize(stream, value, options);
                    stream.Flush(flushToDisk: true);
                }

                cancellationToken.ThrowIfCancellationRequested();
                File.Move(tempPath, path, overwrite: true);
            }
            finally
            {
                TryDeleteTempPath(tempPath);
            }
        }

        internal static async Task WriteAtomicAsync<T>(string path, T value, JsonSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureDirectory(path);

            var tempPath = GetTempPath(path);
            try
            {
                await using (var stream = OpenWriter(tempPath))
                {
                    await JsonSerializer.SerializeAsync(stream, value, options, cancellationToken).ConfigureAwait(false);
                    await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                    stream.Flush(flushToDisk: true);
                }

                cancellationToken.ThrowIfCancellationRequested();
                File.Move(tempPath, path, overwrite: true);
            }
            finally
            {
                TryDeleteTempPath(tempPath);
            }
        }

        /// <summary>
        /// Attempts to deserialize a JSON string into <typeparamref name="T"/>.
        /// Returns <c>null</c> and logs a warning (if a logger is supplied) on
        /// <see cref="JsonException"/> — the canonical "skip corrupt document" helper
        /// used by all file-based store implementations.
        /// </summary>
        internal static T? TryDeserializeDoc<T>(
            string json,
            JsonSerializerOptions? options,
            string path,
            ILogger? logger) where T : class
        {
            try
            {
                return JsonSerializer.Deserialize<T>(json, options);
            }
            catch (JsonException ex)
            {
                logger?.LogWarning(ex, "Skipped corrupt JSON document at {Path}", path);
                return null;
            }
        }

        private static FileStream OpenReader(string path) =>
            new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BufferSize, FileOptions.SequentialScan);

        private static FileStream OpenWriter(string path) =>
            new(path, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.None);

        private static void EnsureDirectory(string path)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
        }

        private static string GetTempPath(string path)
        {
            var directory = Path.GetDirectoryName(path) ?? string.Empty;
            var fileName = Path.GetFileName(path);
            return Path.Combine(directory, $".{fileName}.{Guid.NewGuid():N}.tmp");
        }

        private static void TryDeleteTempPath(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}