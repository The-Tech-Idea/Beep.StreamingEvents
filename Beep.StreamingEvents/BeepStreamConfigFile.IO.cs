using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class BeepStreamConfigFile
    {
        /// <summary>
        /// Validates <paramref name="filePath"/>, resolves it to an absolute path via
        /// <see cref="Path.GetFullPath"/>, and throws descriptive exceptions for null,
        /// whitespace, or missing files.
        /// </summary>
        /// <returns>The absolute (full) path.</returns>
        private static string ResolveReadPath(string filePath, string paramName = "filePath")
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("Config file path must not be null or whitespace.", paramName);
            var fullPath = Path.GetFullPath(filePath);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException($"Configuration file not found: '{fullPath}'", fullPath);
            return fullPath;
        }

        /// <summary>
        /// Resolves the path and reads the file text synchronously.
        /// </summary>
        private static (string FullPath, string Text) ReadConfigText(
            string filePath, string paramName = "filePath")
        {
            var fullPath = ResolveReadPath(filePath, paramName);
            return (fullPath, File.ReadAllText(fullPath));
        }

        /// <summary>
        /// Resolves the path and reads the file text asynchronously.
        /// </summary>
        private static async Task<(string FullPath, string Text)> ReadConfigTextAsync(
            string filePath, string paramName = "filePath", CancellationToken ct = default)
        {
            var fullPath = ResolveReadPath(filePath, paramName);
            return (fullPath, await File.ReadAllTextAsync(fullPath, ct).ConfigureAwait(false));
        }
    }
}
