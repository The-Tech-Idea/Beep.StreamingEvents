using System;
using System.Collections.Generic;
using System.IO;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TheTechIdea.Beep.StreamandEvents.Models;

/// <summary>
/// Top-level YAML/JSON document for bulk topic import/export.
/// </summary>
public sealed class TopicDefinitionFile
{
    public List<TopicFileEntry> Topics { get; set; } = new();

    // ── Deserialise ───────────────────────────────────────────────────────────

    public static TopicDefinitionFile FromYaml(string yaml)
    {
        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .IgnoreUnmatchedProperties()
            .Build();
        return deserializer.Deserialize<TopicDefinitionFile>(yaml) ?? new TopicDefinitionFile();
    }

    public static TopicDefinitionFile FromJson(string json) =>
        System.Text.Json.JsonSerializer.Deserialize<TopicDefinitionFile>(json,
            new System.Text.Json.JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? new TopicDefinitionFile();

    public static TopicDefinitionFile FromFile(string path)
    {
        var text = File.ReadAllText(path);
        return path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? FromJson(text)
            : FromYaml(text);
    }

    // ── Serialise ─────────────────────────────────────────────────────────────

    public string ToYaml()
    {
        var serializer = new SerializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .Build();
        return serializer.Serialize(this);
    }

    public string ToJson() =>
        System.Text.Json.JsonSerializer.Serialize(this,
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
}

/// <summary>Single topic entry within a <see cref="TopicDefinitionFile"/>.</summary>
public sealed class TopicFileEntry
{
    public string Name              { get; set; } = string.Empty;
    public int    Partitions        { get; set; } = 1;
    public int    ReplicationFactor { get; set; } = 1;
    public long   RetentionMs       { get; set; } = 604_800_000;   // 7 days
    public Dictionary<string, string>? Config { get; set; }

    // ── Conversion helpers ────────────────────────────────────────────────────

    public TopicStorageConfig ToStorageConfig() => new()
    {
        RetentionPeriod = RetentionMs <= 0
            ? null
            : TimeSpan.FromMilliseconds(RetentionMs),
        ReplicationFactor = ReplicationFactor,
        IsCompacted = Config?.TryGetValue("cleanup.policy", out var p) == true
                      && p == "compact"
    };

    public static TopicFileEntry FromMetadata(StoredTopicMetadata m) => new()
    {
        Name              = m.TopicName,
        Partitions        = m.PartitionCount,
        ReplicationFactor = m.Config?.ReplicationFactor ?? 1,
        RetentionMs       = m.Config?.RetentionPeriod.HasValue == true
                            ? (long)m.Config.RetentionPeriod.Value.TotalMilliseconds
                            : 604_800_000
    };
}
