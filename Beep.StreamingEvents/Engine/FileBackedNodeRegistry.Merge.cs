using System;
using System.IO;
using System.Text.Json;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class FileBackedNodeRegistry
    {
        private static NodeRegistryFile Load(string path)
        {
            if (!File.Exists(path)) return new NodeRegistryFile();

            try
            {
                var json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<NodeRegistryFile>(json, _readOpts)
                    ?? new NodeRegistryFile();
            }
            catch
            {
                return new NodeRegistryFile();
            }
        }

        /// <summary>
        /// Merges file entries into the in-memory dictionary.
        /// Entries already in memory (with live status) are preserved;
        /// new file entries are added; entries removed from the file are left in memory
        /// (they were registered programmatically at runtime).
        /// </summary>
        private void MergeFileModel(NodeRegistryFile model)
        {
            foreach (var entry in model.Nodes)
            {
                if (string.IsNullOrWhiteSpace(entry.NodeId) || string.IsNullOrWhiteSpace(entry.Url))
                    continue;

                if (!_inner.Contains(entry.NodeId))
                {
                    _inner.Register(new RemoteNodeInfo
                    {
                        NodeId = entry.NodeId,
                        ClusterId = entry.ClusterId,
                        Url = entry.Url,
                        Role = entry.Role,
                        Label = entry.Label ?? entry.NodeId,
                        LeaderUrl = entry.LeaderUrl,
                        Status = "Unknown",
                        RegisteredAt = DateTime.UtcNow,
                    });
                }
            }
        }
    }
}