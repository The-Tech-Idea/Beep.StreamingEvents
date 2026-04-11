using System;
using System.Collections.Generic;
using System.Linq;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>
/// Built-in collection of pre-configured starter profiles for common node deployment topologies.
/// Use <see cref="List"/> to enumerate all profiles or <see cref="GetById"/> to select one by ID.
/// </summary>
public static class NodeRuntimeStarterProfiles
{
    private static readonly IReadOnlyList<NodeRuntimeStarterProfileTemplate> Profiles = new[]
    {
        new NodeRuntimeStarterProfileTemplate(
            Id: "local-quickstart",
            Name: "Local Quickstart",
            Summary: "Single-node setup with SQLite persistence and HTTP status enabled.",
            Description: "Best first run for a single machine. It keeps data in one local SQLite file and keeps the control plane on the same node.",
            Recommended: true,
            Defaults: new NodeRuntimeProfileDefinition(
                NodeId: "local-node-01",
                DisplayName: "Local Quickstart Node",
                Role: "ControllerBroker",
                StorageProvider: "sqlite",
                StorageConnectionOrDataDir: "Data Source=./beep-data/local-quickstart.db",
                ClusterEnabled: false,
                ClusterSeeds: Array.Empty<string>(),
                ReplicationFactor: 1,
                HttpEnabled: true,
                HttpPort: 9090,
                HealthEnabled: true),
            Explanations: new[]
            {
                new NodeRuntimeStarterSettingExplanation("Storage", "SQLite file", "Keeps a restart-safe local state file without needing a separate database server."),
                new NodeRuntimeStarterSettingExplanation("Role", "ControllerBroker", "Runs control and broker duties on one node so the first setup stays simple."),
                new NodeRuntimeStarterSettingExplanation("HTTP", "Enabled on port 9090", "Exposes health and runtime status immediately for local checks.")
            }),

        new NodeRuntimeStarterProfileTemplate(
            Id: "durable-local",
            Name: "Durable Local",
            Summary: "Single-node setup with file-backed local storage for logs and metadata.",
            Description: "Good when you want local durability in ordinary folders instead of a single database file.",
            Recommended: false,
            Defaults: new NodeRuntimeProfileDefinition(
                NodeId: "durable-node-01",
                DisplayName: "Durable Local Node",
                Role: "ControllerBroker",
                StorageProvider: "file",
                StorageConnectionOrDataDir: "./beep-data/runtime",
                ClusterEnabled: false,
                ClusterSeeds: Array.Empty<string>(),
                ReplicationFactor: 1,
                HttpEnabled: true,
                HttpPort: 9090,
                HealthEnabled: true),
            Explanations: new[]
            {
                new NodeRuntimeStarterSettingExplanation("Storage", "File data directory", "Stores segments and metadata in normal folders that are easy to inspect or back up."),
                new NodeRuntimeStarterSettingExplanation("Role", "ControllerBroker", "Keeps the topology simple for one durable local node."),
                new NodeRuntimeStarterSettingExplanation("HTTP", "Enabled on port 9090", "Leaves local diagnostics on by default so the node is easier to operate.")
            }),

        new NodeRuntimeStarterProfileTemplate(
            Id: "small-team-cluster",
            Name: "Small Team Cluster",
            Summary: "Cluster-ready starter with PostgreSQL-backed state and replication defaults for a small team.",
            Description: "Use this when you expect more than one node and want a durable shared backend from the beginning.",
            Recommended: false,
            Defaults: new NodeRuntimeProfileDefinition(
                NodeId: "cluster-node-01",
                DisplayName: "Cluster Starter Node",
                Role: "ControllerBroker",
                StorageProvider: "postgres",
                StorageConnectionOrDataDir: "Host=postgres;Port=5432;Database=beep;Username=beep;Password=secret",
                ClusterEnabled: true,
                ClusterSeeds: Array.Empty<string>(),
                ReplicationFactor: 2,
                HttpEnabled: true,
                HttpPort: 9090,
                HealthEnabled: true),
            Explanations: new[]
            {
                new NodeRuntimeStarterSettingExplanation("Storage", "PostgreSQL", "Starts with a shared durable backend that fits small multi-node deployments."),
                new NodeRuntimeStarterSettingExplanation("Cluster", "Enabled with replication factor 2", "Turns on cluster-safe defaults so you only need to add the real seed addresses."),
                new NodeRuntimeStarterSettingExplanation("Role", "ControllerBroker", "Makes the first node capable of both coordination and broker work while the cluster grows.")
            }),

        new NodeRuntimeStarterProfileTemplate(
            Id: "existing-remote-cluster",
            Name: "Existing Remote Cluster",
            Summary: "Joiner node defaults for connecting a new node to an existing cluster.",
            Description: "Best when the cluster already exists and this machine only needs to join it with safe local persistence.",
            Recommended: false,
            Defaults: new NodeRuntimeProfileDefinition(
                NodeId: "joiner-node-01",
                DisplayName: "Cluster Joiner Node",
                Role: "Broker",
                StorageProvider: "file",
                StorageConnectionOrDataDir: "./beep-data/joiner",
                ClusterEnabled: true,
                ClusterSeeds: Array.Empty<string>(),
                ReplicationFactor: 1,
                HttpEnabled: true,
                HttpPort: 9091,
                HealthEnabled: true),
            Explanations: new[]
            {
                new NodeRuntimeStarterSettingExplanation("Role", "Broker", "Keeps the node focused on broker work instead of becoming the cluster controller."),
                new NodeRuntimeStarterSettingExplanation("Storage", "File data directory", "Keeps local runtime state durable without assuming a separate database for the joiner."),
                new NodeRuntimeStarterSettingExplanation("Cluster", "Enabled with empty seed list", "You add the real remote seed addresses during setup before saving the config.")
            })
    };

    public static IReadOnlyList<NodeRuntimeStarterProfileTemplate> List() => Profiles;

    public static NodeRuntimeStarterProfileTemplate? GetById(string? profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId))
            return null;

        var normalizedId = NormalizeId(profileId);
        return Profiles.FirstOrDefault(profile => string.Equals(profile.Id, normalizedId, StringComparison.OrdinalIgnoreCase));
    }

    public static NodeRuntimeProfileDefinition CreateDefinition(
        string profileId,
        string? nodeId = null,
        string? displayName = null)
    {
        var profile = GetById(profileId)
            ?? throw new ArgumentOutOfRangeException(nameof(profileId), $"Unknown starter profile '{profileId}'.");

        return profile.Defaults with
        {
            NodeId = string.IsNullOrWhiteSpace(nodeId) ? profile.Defaults.NodeId : nodeId.Trim(),
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? profile.Defaults.DisplayName : displayName.Trim(),
        };
    }

    private static string NormalizeId(string profileId)
        => profileId.Trim().Replace('_', '-').Replace(' ', '-').ToLowerInvariant();
}