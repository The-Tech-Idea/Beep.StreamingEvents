using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Config;

/// <summary>
/// Factory for pre-filled <see cref="WizardState"/> objects that match common deployment targets.
/// </summary>
public static class WizardPresets
{
    // ──────────────────────────────────────────────────────────────────────────
    // dev  — local single-node SQLite; ideal for development and rapid prototyping
    // ──────────────────────────────────────────────────────────────────────────
    public static WizardState Dev() => new()
    {
        NodeId          = "dev-node-01",
        DisplayName     = "Dev Node",
        Role            = "ControllerBroker",
        StorageProvider = "sqlite",
        StorageConnectionString = "Data Source=./beep-data/dev.db",
        Topics = new()
        {
            new() { TopicName = "events.in",      Partitions = 1, RetentionDays = "7" },
            new() { TopicName = "events.out",     Partitions = 1, RetentionDays = "7" },
            new() { TopicName = "dead.letters",   Partitions = 1, RetentionDays = "30" },
        },
        ClusterEnabled    = false,
        ClusterSeeds      = new(),
        ReplicationFactor = 1,
        HttpEnabled       = true,
        HttpPort          = 9090,
        HealthEnabled     = true,
        GenerateDockerCompose = false,
        InitStorage       = true,
        ConfigOutputPath  = "./beep-node.json",
    };

    // ──────────────────────────────────────────────────────────────────────────
    // prod — Kubernetes / production; PostgreSQL storage; cluster-aware
    //         NodeId, Role, credentials, and seeds are intentionally left
    //         empty so the wizard still prompts for the critical secrets.
    // ──────────────────────────────────────────────────────────────────────────
    public static WizardState Prod() => new()
    {
        NodeId          = "",           // wizard must ask
        DisplayName     = "Production Node",
        Role            = "",           // wizard must ask
        StorageProvider = "postgres",
        StorageConnectionString = "",   // wizard must ask
        Topics          = new(),        // added post-init via `topic create`
        ClusterEnabled  = true,
        ClusterSeeds    = new(),        // wizard must ask
        ReplicationFactor = 2,
        HttpEnabled     = true,
        HttpPort        = 9090,
        HealthEnabled   = true,
        GenerateDockerCompose = false,
        InitStorage     = false,        // prod: only print the storage init command
        ConfigOutputPath = "./beep-node.json",
    };

    /// <summary>
    /// Returns a preset by name ("dev" or "prod"), or null if the name is unknown.
    /// </summary>
    public static WizardState? GetByName(string name) =>
        name.ToLowerInvariant() switch
        {
            "dev"  => Dev(),
            "prod" => Prod(),
            _      => null
        };

    public static readonly string[] KnownPresets = { "dev", "prod" };
}
