using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class FileBackedNodeRegistry
    {
        /// <summary>
        /// Force an immediate save (bypasses debounce). Useful just before process exit.
        /// </summary>
        public void SaveNow() => SaveSync();

        private void ScheduleSave()
        {
            _saveCts?.Cancel();
            _saveCts = new CancellationTokenSource();
            var ct = _saveCts.Token;
            Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(500, ct).ConfigureAwait(false);
                    await _saveLock.WaitAsync(ct).ConfigureAwait(false);
                    try
                    {
                        SaveSync();
                    }
                    finally
                    {
                        _saveLock.Release();
                    }
                }
                catch (OperationCanceledException)
                {
                }
            }, CancellationToken.None);
        }

        private void SaveSync()
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var model = new NodeRegistryFile
            {
                Description = _fileModel.Description ?? "Beep streaming node registry - auto-managed",
                ProbeIntervalSeconds = _fileModel.ProbeIntervalSeconds,
                ProbeTimeoutSeconds = _fileModel.ProbeTimeoutSeconds,
                Nodes = _inner.GetAll().Select(node => new NodeRegistryEntry
                {
                    NodeId = node.NodeId,
                    ClusterId = node.ClusterId,
                    Url = node.Url,
                    Role = node.Role,
                    Label = string.IsNullOrWhiteSpace(node.Label) ? null : node.Label,
                    LeaderUrl = string.IsNullOrWhiteSpace(node.LeaderUrl) ? null : node.LeaderUrl,
                }).ToList(),
            };

            var tmp = _filePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(model, _writeOpts));
            File.Move(tmp, _filePath, overwrite: true);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_disposed) return;

            _disposed = true;
            _watcher?.Dispose();
            _saveCts?.Cancel();
            _saveCts?.Dispose();
            _saveLock.Dispose();
        }
    }
}