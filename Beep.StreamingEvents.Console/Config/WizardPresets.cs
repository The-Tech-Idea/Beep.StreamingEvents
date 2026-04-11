using System.Collections.Generic;
using System.Linq;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;

namespace TheTechIdea.Beep.StreamandEvents.Config;

/// <summary>
/// Factory for pre-filled <see cref="WizardState"/> objects that match common deployment targets.
/// </summary>
public static class WizardPresets
{
    public static IReadOnlyList<NodeRuntimeStarterProfileTemplate> BeginnerProfiles => NodeRuntimeStarterProfiles.List();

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
    };

    public static WizardState FromStarterProfile(string profileId, WizardState? current = null)
    {
        var profile = NodeRuntimeStarterProfiles.GetById(profileId)
            ?? throw new ArgumentOutOfRangeException(nameof(profileId), $"Unknown starter profile '{profileId}'.");

        var defaults = profile.Defaults;
        var generatedDocker = profile.Id == "small-team-cluster";
        var initStorage = profile.Id != "small-team-cluster";

        return new WizardState
        {
            NodeId = defaults.NodeId,
            DisplayName = defaults.DisplayName ?? string.Empty,
            Role = defaults.Role,
            StorageProvider = defaults.StorageProvider,
            StorageConnectionString = defaults.StorageConnectionOrDataDir ?? string.Empty,
            Topics = current?.Topics ?? new(),
            ClusterEnabled = defaults.ClusterEnabled,
            ClusterSeeds = defaults.ClusterSeeds?.ToList() ?? new(),
            ReplicationFactor = defaults.ReplicationFactor,
            HttpEnabled = defaults.HttpEnabled,
            HttpPort = defaults.HttpPort,
            HealthEnabled = defaults.HealthEnabled,
            GenerateDockerCompose = generatedDocker,
            DockerComposeOutputPath = current?.DockerComposeOutputPath ?? "./docker-compose.yml",
            DryRun = current?.DryRun ?? false,
            InitStorage = initStorage,
            ConfigOutputPath = current?.ConfigOutputPath ?? BeepStreamConfigFile.GetUserNodeConfigPath(),
            GuidedMode = true,
            GuidedProfileId = profile.Id,
            GuidedProfileName = profile.Name,
            GuidedProfileSummary = profile.Summary,
            GuidedProfileExplanations = profile.Explanations.ToList(),
            ShowAdvancedOptions = current?.ShowAdvancedOptions ?? false,
        };
    }

    /// <summary>
    /// Returns a preset by name, or null if the name is unknown.
    /// </summary>
    public static WizardState? GetByName(string name)
    {
        var starterProfile = NodeRuntimeStarterProfiles.GetById(name);
        if (starterProfile is not null)
            return FromStarterProfile(starterProfile.Id);

        return name.ToLowerInvariant() switch
        {
            "dev"  => Dev(),
            "prod" => Prod(),
            _      => null
        };
    }

    public static readonly string[] KnownPresets = BeginnerProfiles
        .Select(profile => profile.Id)
        .Concat(new[] { "dev", "prod" })
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();
}
