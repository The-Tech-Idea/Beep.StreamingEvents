using System;
using System.Linq;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

public static class NodeRuntimeProfileConfigMapper
{
    public static BeepStreamConfigFile BuildConfig(NodeRuntimeProfileDefinition profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var config = new BeepStreamConfigFile();
        config.SetNormalized("nodeId", profile.NodeId);
        config.SetNormalized("displayName", profile.DisplayName);
        config.SetNormalized("role", profile.Role);
        config.SetStorageProviderConfiguration(profile.StorageProvider, profile.StorageConnectionOrDataDir);

        config.Set("cluster.enabled", profile.ClusterEnabled);
        if (profile.ClusterEnabled && profile.ClusterSeeds is { Count: > 0 })
            config.Set("cluster.seeds", string.Join(",", profile.ClusterSeeds.Where(seed => !string.IsNullOrWhiteSpace(seed)).Select(seed => seed.Trim())));
        else
            config.Remove("cluster.seeds");

        config.Set("cluster.replication.factor", Math.Max(1, profile.ReplicationFactor));
        config.Set("http.enabled", profile.HttpEnabled);
        config.Set("http.port", profile.HttpPort);
        config.Set("http.health.enabled", profile.HealthEnabled);
        return config;
    }
}