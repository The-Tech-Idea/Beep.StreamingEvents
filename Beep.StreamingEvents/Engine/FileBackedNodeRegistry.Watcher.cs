using System;
using System.IO;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class FileBackedNodeRegistry
    {
        private void StartWatcher()
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

            _watcher = new FileSystemWatcher(dir, Path.GetFileName(_filePath))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
                EnableRaisingEvents = true,
            };
            _watcher.Changed += OnFileChanged;
        }

        private void OnFileChanged(object sender, FileSystemEventArgs e)
        {
            Task.Run(async () =>
            {
                await Task.Delay(300).ConfigureAwait(false);
                try
                {
                    var model = Load(_filePath);
                    MergeFileModel(model);
                    _fileModel.ProbeIntervalSeconds = model.ProbeIntervalSeconds;
                    _fileModel.ProbeTimeoutSeconds = model.ProbeTimeoutSeconds;
                }
                catch
                {
                }
            });
        }
    }
}