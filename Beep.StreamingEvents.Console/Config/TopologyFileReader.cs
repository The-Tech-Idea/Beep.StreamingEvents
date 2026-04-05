using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TheTechIdea.Beep.StreamandEvents.Config;

/// <summary>
/// Reads a YAML (or JSON) topology file and converts it into a <see cref="WizardState"/>.
/// Skips the interactive wizard; allows fully scripted installs.
/// </summary>
public static class TopologyFileReader
{
    // ── Public entry point ────────────────────────────────────────────────────

    /// <summary>
    /// Reads the topology file at <paramref name="filePath"/> and returns the
    /// corresponding <see cref="WizardState"/>, or throws on schema violations.
    /// </summary>
    public static async System.Threading.Tasks.Task<WizardState> ReadAsync(
        string filePath,
        System.Threading.CancellationToken ct = default)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Topology file not found: {filePath}");

        var raw = await File.ReadAllTextAsync(filePath, Encoding.UTF8, ct).ConfigureAwait(false);
        var ext = Path.GetExtension(filePath).ToLowerInvariant();

        TopologyDocument doc = ext switch
        {
            ".json"          => ReadJson(raw),
            ".yaml" or ".yml" => ReadYaml(raw),
            _ => throw new NotSupportedException($"Unsupported topology file extension: {ext}")
        };

        return ToState(doc);
    }

    /// <summary>Synchronous overload for callers that cannot use async.</summary>
    public static WizardState Read(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Topology file not found: {filePath}");

        var raw = File.ReadAllText(filePath, Encoding.UTF8);
        var ext = Path.GetExtension(filePath).ToLowerInvariant();

        TopologyDocument doc = ext switch
        {
            ".json"          => ReadJson(raw),
            ".yaml" or ".yml" => ReadYaml(raw),
            _ => throw new NotSupportedException($"Unsupported topology file extension: {ext}")
        };

        return ToState(doc);
    }

    // ── Parsers ───────────────────────────────────────────────────────────────

    private static TopologyDocument ReadYaml(string raw)
    {
        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .IgnoreUnmatchedProperties()
            .Build();
        return deserializer.Deserialize<TopologyDocument>(raw)
               ?? throw new InvalidDataException("Topology file is empty or invalid.");
    }

    private static TopologyDocument ReadJson(string raw)
    {
        return System.Text.Json.JsonSerializer.Deserialize<TopologyDocument>(raw,
            new System.Text.Json.JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            })
            ?? throw new InvalidDataException("Topology JSON file is empty or invalid.");
    }

    // ── Mapping ───────────────────────────────────────────────────────────────

    private static WizardState ToState(TopologyDocument doc)
    {
        var state = new WizardState();

        // Node
        if (doc.Node != null)
        {
            if (!string.IsNullOrWhiteSpace(doc.Node.Id))          state.NodeId      = doc.Node.Id;
            if (!string.IsNullOrWhiteSpace(doc.Node.DisplayName)) state.DisplayName = doc.Node.DisplayName;
            if (!string.IsNullOrWhiteSpace(doc.Node.Role))        state.Role        = doc.Node.Role;
        }

        // Storage
        if (doc.Storage != null)
        {
            if (!string.IsNullOrWhiteSpace(doc.Storage.Provider))
                state.StorageProvider = doc.Storage.Provider;
            if (!string.IsNullOrWhiteSpace(doc.Storage.ConnectionString))
                state.StorageConnectionString = doc.Storage.ConnectionString;
        }

        // Topics
        if (doc.Topics != null)
        {
            state.Topics = doc.Topics.Select(t => new TopicDefinition
            {
                TopicName     = t.Name ?? "",
                Partitions    = t.Partitions > 0 ? t.Partitions : 1,
                RetentionDays = t.RetentionDays > 0 ? t.RetentionDays.ToString() : "7"
            }).ToList();
        }

        // Cluster
        if (doc.Cluster != null)
        {
            state.ClusterEnabled      = doc.Cluster.Enabled;
            state.ClusterSeeds        = doc.Cluster.Seeds ?? new();
            state.ReplicationFactor   = doc.Cluster.ReplicationFactor > 0
                                        ? doc.Cluster.ReplicationFactor : 1;
        }

        // HTTP
        if (doc.Http != null)
        {
            state.HttpEnabled   = doc.Http.Enabled;
            state.HttpPort      = doc.Http.Port > 0 ? doc.Http.Port : 9090;
            state.HealthEnabled = doc.Http.Health;
        }

        return state;
    }

    // ── POCO models for YAML/JSON deserialization ─────────────────────────────

    private sealed class TopologyDocument
    {
        public NodeSection?     Node     { get; set; }
        public StorageSection?  Storage  { get; set; }
        public List<TopicSection>? Topics { get; set; }
        public ClusterSection?  Cluster  { get; set; }
        public HttpSection?     Http     { get; set; }
    }

    private sealed class NodeSection
    {
        public string? Id          { get; set; }
        public string? DisplayName { get; set; }
        public string? Role        { get; set; }
    }

    private sealed class StorageSection
    {
        public string? Provider         { get; set; }
        public string? ConnectionString { get; set; }
    }

    private sealed class TopicSection
    {
        public string? Name          { get; set; }
        public int     Partitions    { get; set; } = 1;
        public int     RetentionDays { get; set; } = 7;
    }

    private sealed class ClusterSection
    {
        public bool          Enabled           { get; set; }
        public List<string>? Seeds             { get; set; }
        public int           ReplicationFactor { get; set; } = 1;
    }

    private sealed class HttpSection
    {
        public bool Enabled { get; set; }
        public int  Port    { get; set; } = 9090;
        public bool Health  { get; set; } = true;
    }
}
