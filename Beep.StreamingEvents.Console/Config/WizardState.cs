using System.Collections.Generic;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;

namespace TheTechIdea.Beep.StreamandEvents.Config;

/// <summary>
/// Accumulates all settings collected by the bootstrap wizard.
/// Both the interactive wizard and the topology-file reader populate this object,
/// which is then written to <c>beep-node.json</c> by <see cref="NodeConfigWriter"/>.
/// </summary>
public sealed class WizardState
{
    // ── Node identity ─────────────────────────────────────────────────────────
    public string NodeId          { get; set; } = "node-01";
    public string DisplayName     { get; set; } = "My Beep Node";
    public string Role            { get; set; } = "ControllerBroker";   // ControllerBroker | Broker | Replica

    // ── Storage ───────────────────────────────────────────────────────────────
    public string StorageProvider { get; set; } = "sqlite";             // sqlite | litedb | postgres | sqlserver | redis | inmemory

    /// <summary>
    /// Provider-specific connection string (raw).
    /// Writers read this to build the correct storage.{provider}.connectionString key.
    /// </summary>
    public string StorageConnectionString { get; set; } = "Data Source=./beep-data/node.db";

    // ── Topics ────────────────────────────────────────────────────────────────
    public List<TopicDefinition> Topics { get; set; } = new();

    // ── Cluster ───────────────────────────────────────────────────────────────
    public bool ClusterEnabled      { get; set; } = false;
    public List<string> ClusterSeeds { get; set; } = new();
    public int ReplicationFactor    { get; set; } = 1;

    // ── HTTP / observability ──────────────────────────────────────────────────
    public bool HttpEnabled { get; set; } = false;
    public int  HttpPort    { get; set; } = 9090;
    public bool HealthEnabled { get; set; } = true;

    // ── Docker compose ────────────────────────────────────────────────────────
    public bool GenerateDockerCompose    { get; set; } = false;
    public string DockerComposeOutputPath { get; set; } = "./docker-compose.yml";

    // ── Mode flags ────────────────────────────────────────────────────────────
    public bool DryRun     { get; set; } = false;
    public bool InitStorage { get; set; } = true;

    // ── Output path ───────────────────────────────────────────────────────────
    public string ConfigOutputPath { get; set; } = BeepStreamConfigFile.GetUserNodeConfigPath();

    // ── Guided mode ───────────────────────────────────────────────────────────
    public bool GuidedMode { get; set; } = false;
    public bool ShowAdvancedOptions { get; set; } = false;
    public string? GuidedProfileId { get; set; }
    public string? GuidedProfileName { get; set; }
    public string? GuidedProfileSummary { get; set; }
    public List<NodeRuntimeStarterSettingExplanation> GuidedProfileExplanations { get; set; } = new();
}

