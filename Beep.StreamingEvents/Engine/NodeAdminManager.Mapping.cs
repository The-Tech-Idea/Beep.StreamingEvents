using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class NodeAdminManager
    {
        private static NodeConfigRecord SpecToRecord(NodeSpec spec) => new()
        {
            NodeId = spec.NodeId,
            ClusterId = spec.ClusterId,
            Role = spec.RoleKind.ToString(),
            AdvertisedEndpoint = spec.AdvertisedEndpoint,
            Port = spec.Port,
            StorageProvider = BeepStreamConfigFile.NormalizeProviderName(spec.StorageProvider),
            StorageDataDir = spec.StorageConfig?.GetValueOrDefault("dataDir"),
            StorageConnectionString = spec.StorageConfig?.GetValueOrDefault("connectionString"),
            ClusterSeeds = spec.ClusterSeeds is { Length: > 0 }
                ? string.Join(",", spec.ClusterSeeds)
                : null,
            ReplicationFactor = spec.ReplicationFactor > 0 ? spec.ReplicationFactor : 1,
        };

        private static NodeConfigRecord MergeRecord(NodeConfigRecord? existing, NodeSpec spec)
        {
            if (existing is null) return SpecToRecord(spec);

            existing.NodeId = spec.NodeId;
            if (!string.IsNullOrWhiteSpace(spec.ClusterId)) existing.ClusterId = spec.ClusterId;
            if (!string.IsNullOrWhiteSpace(spec.Role)) existing.Role = spec.RoleKind.ToString();
            if (!string.IsNullOrWhiteSpace(spec.AdvertisedEndpoint)) existing.AdvertisedEndpoint = spec.AdvertisedEndpoint;
            if (spec.Port > 0) existing.Port = spec.Port;
            if (!string.IsNullOrWhiteSpace(spec.StorageProvider))
            {
                existing.StorageProvider = BeepStreamConfigFile.NormalizeProviderName(spec.StorageProvider);
                existing.StorageDataDir = spec.StorageConfig?.GetValueOrDefault("dataDir");
                existing.StorageConnectionString = spec.StorageConfig?.GetValueOrDefault("connectionString");
            }

            if (spec.ClusterSeeds is { Length: > 0 })
            {
                existing.ClusterSeeds = string.Join(",", spec.ClusterSeeds);
                if (spec.ReplicationFactor > 0)
                    existing.ReplicationFactor = spec.ReplicationFactor;
            }

            return existing;
        }

        private static void ApplyStorageConfig(NodeConfigRecord record, string provider,
            Dictionary<string, string>? config)
        {
            if (provider.Equals("file", StringComparison.OrdinalIgnoreCase))
            {
                record.StorageDataDir = config?.GetValueOrDefault("dataDir") ?? "./beep-data";
                record.StorageConnectionString = null;
            }
            else
            {
                record.StorageDataDir = null;
                record.StorageConnectionString = config?.GetValueOrDefault("connectionString");
            }
        }

        private static RemoteNodeInfo SpecToRegistryEntry(NodeSpec spec) => new()
        {
            NodeId = spec.NodeId,
            ClusterId = spec.ClusterId,
            Url = spec.AdvertisedEndpoint ?? string.Empty,
            Role = spec.RoleKind.ToString(),
            LeaderUrl = spec.LeaderUrl,
            Label = spec.Label ?? spec.NodeId,
            Status = "configured",
        };
    }
}