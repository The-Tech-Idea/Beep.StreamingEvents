using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Storage;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Kafka-style text configuration file parser and writer.
    /// Supports <c>.properties</c> format: <c>key=value</c> lines, <c>#</c> comments, blank lines.
    /// Keys are hierarchical and dot-separated (e.g. <c>cluster.id=my-cluster</c>).
    /// </summary>
    public sealed partial class BeepStreamConfigFile
    {
        private readonly Dictionary<string, string> _properties = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>All loaded key-value pairs.</summary>
        public IReadOnlyDictionary<string, string> Properties => _properties;

        // ── Constructors ──────────────────────────────────────────────────────

        public BeepStreamConfigFile() { }

        public BeepStreamConfigFile(IDictionary<string, string> properties)
        {
            foreach (var kv in properties)
                _properties[kv.Key] = kv.Value;
        }

        // ── Parse from file / string ──────────────────────────────────────────

        /// <summary>Load configuration from a file path.</summary>
        public static BeepStreamConfigFile Load(string filePath)
        {
            var (_, text) = ReadConfigText(filePath, nameof(filePath));
            return Parse(text);
        }

        /// <summary>Load configuration from a file path (async).</summary>
        public static async Task<BeepStreamConfigFile> LoadAsync(string filePath)
        {
            var (_, text) = await ReadConfigTextAsync(filePath, nameof(filePath)).ConfigureAwait(false);
            return Parse(text);
        }

        /// <summary>Parse configuration from a text string in .properties format.</summary>
        public static BeepStreamConfigFile Parse(string text)
        {
            var config = new BeepStreamConfigFile();
            if (string.IsNullOrWhiteSpace(text)) return config;

            var lineNumber = 0;
            foreach (var rawLine in text.Split('\n'))
            {
                lineNumber++;
                var line = rawLine.Trim();

                // Skip blank lines and comments
                if (line.Length == 0 || line[0] == '#' || line[0] == '!') continue;

                var eqIndex = line.IndexOf('=');
                if (eqIndex < 1)
                    throw new FormatException($"Invalid configuration line {lineNumber}: '{line}'. Expected 'key=value' format.");

                var key = line[..eqIndex].Trim();
                var value = line[(eqIndex + 1)..].Trim();
                config._properties[key] = value;
            }

            return config;
        }

        // ── Save to file / string ─────────────────────────────────────────────

        /// <summary>Save configuration to a file path.</summary>
        public void Save(string filePath)
        {
            File.WriteAllText(filePath, ToString());
        }

        /// <summary>Save configuration to a file path (async).</summary>
        public async Task SaveAsync(string filePath)
        {
            await File.WriteAllTextAsync(filePath, ToString()).ConfigureAwait(false);
        }

        /// <summary>
        /// Serialize all properties to .properties format text.
        /// Always uses <c>\n</c> (Unix) line endings for cross-platform portability.
        /// </summary>
        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append("# Beep Streaming Configuration\n");
            sb.Append($"# Generated: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC\n");
            sb.Append('\n');

            string lastSection = null;
            foreach (var kv in _properties.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
            {
                var section = kv.Key.Contains('.') ? kv.Key[..kv.Key.IndexOf('.')] : "";
                if (section != lastSection)
                {
                    if (lastSection != null) sb.Append('\n');
                    lastSection = section;
                }
                sb.Append($"{kv.Key}={kv.Value}\n");
            }

            return sb.ToString();
        }

        // ── Typed getters ─────────────────────────────────────────────────────

        /// <summary>
        /// Validate the configuration for common problems: required keys, conflicting values,
        /// and unreachable connection strings. Returns a list of warnings/errors (empty when clean).
        /// </summary>
        public IReadOnlyList<string> Validate()
        {
            var issues = new List<string>();

            // Provider names: validate the full public provider-key surface.
            ValidateProviderName(issues, "storage.provider", GetString("storage.provider") ?? GetString("storage.type"));
            ValidateProviderName(issues, "checkpoint.provider", GetString("checkpoint.provider"));
            ValidateProviderName(issues, "idempotency.provider", GetString("idempotency.provider"));
            ValidateProviderName(issues, "dlq.provider", GetString("dlq.provider"));
            ValidateProviderName(issues, "outbox.provider", GetString("outbox.provider"));
            ValidateProviderName(issues, "dlq.reprocessor.provider", GetString("dlq.reprocessor.provider"));
            ValidateProviderName(issues, "leader.election.provider", GetString("leader.election.provider"));
            ValidateProviderName(issues, "event.store.provider", GetString("event.store.provider"));
            ValidateProviderName(issues, "payload.store.provider", GetString("payload.store.provider"));
            ValidateProviderName(issues, "saga.store.provider", GetString("saga.store.provider"));
            ValidateProviderName(issues, "offset.seeker.provider", GetString("offset.seeker.provider"));
            ValidateProviderName(issues, "schema.registry.provider", GetString("schema.registry.provider"));
            ValidateProviderName(issues, "lock.provider", GetString("lock.provider"));
            ValidateProviderName(issues, "lag.monitor.provider", GetString("lag.monitor.provider"));
            ValidateProviderName(issues, "tenant.registry.provider", GetString("tenant.registry.provider"));
            ValidateProviderName(issues, "snapshot.store.provider", GetString("snapshot.store.provider"));

            var storageProvider = NormalizeProviderNameForConfig(GetString("storage.provider") ?? GetString("storage.type"));
            if (!string.IsNullOrWhiteSpace(storageProvider))
            {
                if (string.Equals(GetString("lag.monitor.provider"), "file", StringComparison.OrdinalIgnoreCase))
                    issues.Add("lag.monitor.provider=file is not supported by the built-in File provider.");
            }

            var usesFileStorageSettings = string.Equals(storageProvider, "file", StringComparison.OrdinalIgnoreCase)
                || ContainsKey("storage.file.data.dir")
                || ContainsKey("storage.file.segment.max.bytes")
                || ContainsKey("storage.file.index.interval");

            if (usesFileStorageSettings)
            {
                if (string.IsNullOrWhiteSpace(GetString("storage.file.data.dir")))
                {
                    if (string.Equals(storageProvider, "file", StringComparison.OrdinalIgnoreCase))
                        issues.Add("storage.provider=file requires storage.file.data.dir to be set.");
                    else
                        issues.Add("File storage settings require storage.file.data.dir to be set.");
                }

                ValidatePositiveLong(issues, "storage.file.segment.max.bytes", GetString("storage.file.segment.max.bytes"));
                ValidatePositiveInt(issues, "storage.file.index.interval", GetString("storage.file.index.interval"));

                if (TryParsePositiveLong(GetString("storage.file.segment.max.bytes"), out var segmentMaxBytes)
                    && TryParsePositiveInt(GetString("storage.file.index.interval"), out var indexInterval)
                    && indexInterval > segmentMaxBytes)
                {
                    issues.Add($"storage.file.index.interval ({indexInterval}) must be less than or equal to storage.file.segment.max.bytes ({segmentMaxBytes}).");
                }
            }

            // SQLite/LiteDB: connection string is required
            if (string.Equals(storageProvider, "sqlite", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(GetString("storage.sqlite.connection.string")))
                    issues.Add("storage.provider=sqlite requires storage.sqlite.connection.string to be set.");
            }

            if (string.Equals(storageProvider, "litedb", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(GetString("storage.litedb.connection.string")))
                    issues.Add("storage.provider=litedb requires storage.litedb.connection.string to be set.");
            }

            // Tiered storage: warm threshold must be less than cold, cold less than archive
            if (GetBool("tier.enabled", false))
            {
                var warm = ContainsKey("tier.warm.age.ms") ? GetLong("tier.warm.age.ms") : (long?)null;
                var cold = ContainsKey("tier.cold.age.ms") ? GetLong("tier.cold.age.ms") : (long?)null;
                var archive = ContainsKey("tier.archive.age.ms") ? GetLong("tier.archive.age.ms") : (long?)null;

                if (warm.HasValue && cold.HasValue && warm.Value >= cold.Value)
                    issues.Add($"tier.warm.age.ms ({warm}) must be less than tier.cold.age.ms ({cold}).");
                if (cold.HasValue && archive.HasValue && cold.Value >= archive.Value)
                    issues.Add($"tier.cold.age.ms ({cold}) must be less than tier.archive.age.ms ({archive}).");

                ValidateTierObjectStoreProvider(issues, "tier.object.store.provider", GetString("tier.object.store.provider"), fallbackProvider: "filesystem");

                var coldProvider = GetString("tier.cold.provider");
                if (!string.IsNullOrWhiteSpace(coldProvider))
                {
                    ValidateTierObjectStoreProvider(
                        issues,
                        "tier.cold.provider",
                        coldProvider,
                        BlobObjectStoreFactory.NormalizeProviderName(GetString("tier.object.store.provider")));
                }

                var archiveProvider = GetString("tier.archive.provider");
                if (!string.IsNullOrWhiteSpace(archiveProvider))
                {
                    ValidateTierObjectStoreProvider(
                        issues,
                        "tier.archive.provider",
                        archiveProvider,
                        BlobObjectStoreFactory.NormalizeProviderName(GetString("tier.object.store.provider")));
                }
            }

            // Node ID: warn if suspiciously long
            var nodeId = GetString("node.id");
            if (nodeId != null && nodeId.Length > 128)
                issues.Add($"node.id is {nodeId.Length} chars — consider keeping it under 128.");

            return issues;
        }

        private static void ValidateProviderName(List<string> issues, string configKey, string? rawProviderName)
        {
            if (string.IsNullOrWhiteSpace(rawProviderName))
                return;

            var providerName = NormalizeProviderNameForConfig(rawProviderName);
            var known = new[] { "memory", "file", "sqlite", "litedb", "redis", "sqlserver", "postgres" };
            if (!known.Contains(providerName, StringComparer.OrdinalIgnoreCase))
                issues.Add($"Unknown {configKey} '{rawProviderName}'. Known: {string.Join(", ", known)}.");
        }

        private static void ValidateTierObjectStoreProvider(List<string> issues, string configKey, string? rawProviderName, string fallbackProvider)
        {
            var providerName = BlobObjectStoreFactory.NormalizeProviderName(rawProviderName, fallbackProvider);
            var known = new[] { "filesystem", "beep", "objectstore", "beepobjectstore" };
            if (!known.Contains(providerName, StringComparer.OrdinalIgnoreCase))
                issues.Add($"Unsupported {configKey} '{rawProviderName}'. Supported values: filesystem, beep, objectstore.");
        }

        private static void ValidatePositiveLong(List<string> issues, string configKey, string? rawValue)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
                return;

            if (!TryParsePositiveLong(rawValue, out _))
                issues.Add($"{configKey} must be a positive integer.");
        }

        private static void ValidatePositiveInt(List<string> issues, string configKey, string? rawValue)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
                return;

            if (!TryParsePositiveInt(rawValue, out _))
                issues.Add($"{configKey} must be a positive integer.");
        }

        private static bool TryParsePositiveLong(string? rawValue, out long value)
        {
            if (long.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value > 0)
                return true;

            value = 0;
            return false;
        }

        private static bool TryParsePositiveInt(string? rawValue, out int value)
        {
            if (int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value > 0)
                return true;

            value = 0;
            return false;
        }

        public string GetString(string key, string defaultValue = null)
            => _properties.TryGetValue(key, out var v) ? v : defaultValue;

        public int GetInt(string key, int defaultValue = 0)
            => _properties.TryGetValue(key, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : defaultValue;

        public long GetLong(string key, long defaultValue = 0)
            => _properties.TryGetValue(key, out var v) && long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : defaultValue;

        public bool GetBool(string key, bool defaultValue = false)
            => _properties.TryGetValue(key, out var v) ? v.Equals("true", StringComparison.OrdinalIgnoreCase) : defaultValue;

        public double GetDouble(string key, double defaultValue = 0.0)
            => _properties.TryGetValue(key, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : defaultValue;

        /// <summary>
        /// Parse a duration string: supports <c>ms</c>, <c>s</c>, <c>m</c>, <c>h</c>, <c>d</c> suffixes or plain milliseconds.
        /// Examples: "30s", "5m", "100ms", "1h", "7d", "30000"
        /// </summary>
        public TimeSpan GetTimeSpan(string key, TimeSpan defaultValue = default)
        {
            if (!_properties.TryGetValue(key, out var v) || string.IsNullOrWhiteSpace(v))
                return defaultValue;
            return ParseDuration(v);
        }

        public T GetEnum<T>(string key, T defaultValue = default) where T : struct, Enum
            => _properties.TryGetValue(key, out var v) && Enum.TryParse<T>(v, ignoreCase: true, out var e) ? e : defaultValue;

        /// <summary>Get a comma-separated list of strings.</summary>
        public string[] GetStringList(string key, string[] defaultValue = null)
        {
            if (!_properties.TryGetValue(key, out var v) || string.IsNullOrWhiteSpace(v))
                return defaultValue ?? Array.Empty<string>();
            return v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        // ── Typed setters ─────────────────────────────────────────────────────

        public void Set(string key, string value) => _properties[key] = value;
        public void Set(string key, int value) => _properties[key] = value.ToString(CultureInfo.InvariantCulture);
        public void Set(string key, long value) => _properties[key] = value.ToString(CultureInfo.InvariantCulture);
        public void Set(string key, bool value) => _properties[key] = value ? "true" : "false";
        public void Set(string key, double value) => _properties[key] = value.ToString(CultureInfo.InvariantCulture);
        public void Set(string key, TimeSpan value) => _properties[key] = FormatDuration(value);
        public void Set<T>(string key, T value) where T : struct, Enum => _properties[key] = value.ToString();

        public bool ContainsKey(string key) => _properties.ContainsKey(key);
        public bool Remove(string key) => _properties.Remove(key);

        // ── Build typed configs from properties ───────────────────────────────

        /// <summary>
        /// Build a <see cref="BeepStreamNodeConfig"/> from the loaded properties.
        /// Uses the <c>node.*</c> key prefix.
        /// </summary>
        public BeepStreamNodeConfig ToNodeConfig()
        {
            return new BeepStreamNodeConfig
            {
                NodeId = GetString("node.id"),
                Role = GetEnum("node.role", NodeRole.Broker),
                DefaultPartitionCount = GetInt("node.default.partition.count", 4),
                ChannelCapacity = GetInt("node.channel.capacity", 10_000),
                ShutdownDrainTimeout = GetTimeSpan("node.shutdown.drain.timeout", TimeSpan.FromSeconds(15)),
                RetentionSweepInterval = ContainsKey("node.retention.sweep.interval")
                    ? GetTimeSpan("node.retention.sweep.interval")
                    : TimeSpan.FromMinutes(5),
                DefaultTopicConfig = new TopicStorageConfig
                {
                    RetentionPeriod = ContainsKey("node.topic.retention.period")
                        ? GetTimeSpan("node.topic.retention.period")
                        : TimeSpan.FromDays(7),
                    MaxSizeBytes = ContainsKey("node.topic.max.size.bytes")
                        ? GetLong("node.topic.max.size.bytes")
                        : null,
                    IsCompacted = GetBool("node.topic.compacted", false),
                    ReplicationFactor = GetInt("node.topic.replication.factor", 1)
                }
            };
        }

        /// <summary>
        /// Build a <see cref="BeepStreamClusterConfig"/> from the loaded properties.
        /// Uses the <c>cluster.*</c> and <c>replication.*</c> key prefixes.
        /// Node definitions use <c>cluster.nodes.N.*</c> indexed keys.
        /// </summary>
        public BeepStreamClusterConfig ToClusterConfig()
        {
            var nodes = ParseNodeList();

            return new BeepStreamClusterConfig
            {
                ClusterId = GetString("cluster.id"),
                ReplicationFactor = GetInt("cluster.replication.factor", 1),
                InitialNodes = nodes,
                HealthCheckInterval = GetTimeSpan("cluster.health.check.interval", TimeSpan.FromSeconds(10)),
                SuspectThreshold = GetTimeSpan("cluster.suspect.threshold", TimeSpan.FromSeconds(10)),
                NodeDeadThreshold = GetTimeSpan("cluster.node.dead.threshold", TimeSpan.FromSeconds(30)),
                MinNodes = GetInt("cluster.min.nodes", 1),
                EnableAutoFailover = GetBool("cluster.auto.failover", true),
                DefaultAssignmentStrategy = GetEnum("cluster.assignment.strategy", AssignmentStrategy.RoundRobin),
                SessionTimeout = GetTimeSpan("cluster.session.timeout", TimeSpan.FromSeconds(30)),
                ConsumerHeartbeatInterval = GetTimeSpan("cluster.consumer.heartbeat.interval", TimeSpan.FromSeconds(3)),
                RebalanceTimeout = GetTimeSpan("cluster.rebalance.timeout", TimeSpan.FromSeconds(60)),
                CooperativeRebalanceEnabled = GetBool("cluster.cooperative.rebalance", false),
                Replication = new ReplicationConfig
                {
                    ReplicationFactor = GetInt("replication.factor", 1),
                    MinInSyncReplicas = GetInt("replication.min.insync.replicas", 1),
                    DefaultAcks = GetEnum("replication.acks", AcksMode.Leader),
                    AllowUncleanLeaderElection = GetBool("replication.unclean.leader.election", false),
                    ReplicaLagMaxTime = GetTimeSpan("replication.lag.max.time", TimeSpan.FromSeconds(10)),
                    ReplicaFetchMaxBytes = GetInt("replication.fetch.max.bytes", 1_048_576)
                }
            };
        }

        /// <summary>
        /// Build a <see cref="TopicDescriptor"/> from the loaded properties.
        /// Uses the <c>topic.*</c> key prefix.
        /// </summary>
        public TopicDescriptor ToTopicDescriptor()
        {
            return new TopicDescriptor
            {
                TopicName = GetString("topic.name"),
                Domain = GetString("topic.domain"),
                Aggregate = GetString("topic.aggregate"),
                EventName = GetString("topic.event.name"),
                SchemaMajorVersion = GetInt("topic.schema.version", 1),
                PartitionCount = GetInt("topic.partition.count", 1),
                ReplicationFactor = GetInt("topic.replication.factor", 1),
                RetentionPolicy = GetString("topic.retention.policy", "7d"),
                OwnerService = GetString("topic.owner.service"),
                IsCompacted = GetBool("topic.compacted", false),
                IsTombstoneAllowed = GetBool("topic.tombstone.allowed", false),
                RequiredCompatibilityMode = GetEnum("topic.compatibility.mode", SchemaCompatibilityMode.Backward)
            };
        }

        /// <summary>
        /// Build a <see cref="SubscriptionDescriptor"/> from the loaded properties.
        /// Uses the <c>consumer.*</c> key prefix.
        /// </summary>
        public SubscriptionDescriptor ToSubscriptionDescriptor()
        {
            // Duplicate / idempotency policy
            DuplicateEventPolicy dupPolicy = null;
            if (ContainsKey("consumer.idempotency.enabled")
                || ContainsKey("consumer.idempotency.window")
                || ContainsKey("consumer.duplicate.action"))
            {
                dupPolicy = new DuplicateEventPolicy
                {
                    Enabled = GetBool("consumer.idempotency.enabled", true),
                    PreferIdempotencyKey = GetBool("consumer.idempotency.prefer.key", true),
                    Window = GetTimeSpan("consumer.idempotency.window", TimeSpan.FromHours(24)),
                    Action = GetEnum("consumer.duplicate.action", DuplicateEventAction.Skip),
                };
            }

            return new SubscriptionDescriptor
            {
                TopicName = GetString("consumer.topic"),
                DeliverySemantics = GetEnum("consumer.delivery.semantics", DeliverySemantics.AtLeastOnce),
                AckStrategy = GetEnum("consumer.ack.strategy", AckStrategy.AfterHandler),
                DuplicatePolicy = dupPolicy,
                GroupPolicy = new ConsumerGroupPolicy
                {
                    GroupId = GetString("consumer.group.id"),
                    MaxConcurrency = GetInt("consumer.max.concurrency", 1),
                    PreserveOrdering = GetBool("consumer.preserve.ordering", true),
                    ShutdownDrainTimeout = GetTimeSpan("consumer.shutdown.drain.timeout", TimeSpan.FromSeconds(30)),
                    AutoCommit = GetBool("consumer.auto.commit", false)
                }
            };
        }

        /// <summary>
        /// Build a <see cref="StreamRetryPolicy"/> from the loaded properties.
        /// Uses the <c>retry.*</c> key prefix.
        /// </summary>
        public StreamRetryPolicy ToRetryPolicy()
        {
            return new StreamRetryPolicy
            {
                MaxAttempts = GetInt("retry.max.attempts", 3),
                BaseDelay = GetTimeSpan("retry.base.delay", TimeSpan.FromSeconds(1)),
                BackoffMode = GetEnum("retry.backoff.mode", BackoffMode.Exponential),
                MaxDelay = GetTimeSpan("retry.max.delay", TimeSpan.FromSeconds(60)),
                NonRetryableExceptions = GetStringList("retry.non.retryable.exceptions"),
                SendToDeadLetterOnExhaustion = GetBool("retry.dead.letter.on.exhaustion", true)
            };
        }

        /// <summary>
        /// Build a <see cref="BeepStreamingOptions"/> from the loaded properties.
        /// Reads per-concern provider keys (<c>storage.provider</c>, <c>idempotency.provider</c>, etc.)
        /// and backward-compatible <c>storage.type</c>.
        /// </summary>
        public BeepStreamingOptions ToStreamingOptions()
        {
            return new BeepStreamingOptions
            {
                InstanceId = GetString("node.id") ?? GetString("instance.id"),
                ClusterId = GetString("cluster.id"),
                Role = GetEnum("node.role", NodeRole.ControllerBroker),
                // storage.provider takes precedence; fall back to legacy storage.type
                StorageProviderName = GetString("storage.provider")
                    ?? GetString("storage.type")
                    ?? (ContainsKey("storage.file.data.dir") ? "file" : null),
                IdempotencyProviderName = GetString("idempotency.provider"),
                DeadLetterProviderName = GetString("dlq.provider"),
                OutboxProviderName = GetString("outbox.provider"),
                CheckpointProviderName = GetString("checkpoint.provider"),
                LeaderElectionProviderName = GetString("leader.election.provider"),
                EventStoreProviderName = GetString("event.store.provider"),
                PayloadStoreProviderName = GetString("payload.store.provider"),
                SagaStoreProviderName = GetString("saga.store.provider"),
                OffsetSeekerProviderName = GetString("offset.seeker.provider"),
                SchemaRegistryProviderName = GetString("schema.registry.provider"),
                DistributedLockProviderName = GetString("lock.provider"),
                DlqReprocessorProviderName = GetString("dlq.reprocessor.provider"),
                ConsumerLagMonitorProviderName = GetString("lag.monitor.provider"),
                TenantRegistryProviderName = GetString("tenant.registry.provider"),
                SnapshotStoreProviderName = GetString("snapshot.store.provider"),

                // Tiered storage
                TieredStorage = GetBool("tier.enabled", false)
                    ? new TieredStorageOptions
                    {
                        Enabled = true,
                        ObjectStoreProviderName = GetString("tier.object.store.provider"),
                        ObjectStoreBasePath = GetString("tier.object.store.base.path"),
                        WarmAgeThresholdMs = ContainsKey("tier.warm.age.ms")
                            ? GetLong("tier.warm.age.ms") : null,
                        ColdAgeThresholdMs = ContainsKey("tier.cold.age.ms")
                            ? GetLong("tier.cold.age.ms") : null,
                        ColdProviderName = GetString("tier.cold.provider"),
                        ColdBucket = GetString("tier.cold.bucket"),
                        ArchiveAgeThresholdMs = ContainsKey("tier.archive.age.ms")
                            ? GetLong("tier.archive.age.ms") : null,
                        ArchiveProviderName = GetString("tier.archive.provider"),
                        ArchiveBucket = GetString("tier.archive.bucket"),
                        CompressOnMigrate = GetBool("tier.compress.on.migrate", true),
                        VerifyAfterMigration = GetBool("tier.verify.after.migration", true),
                        MaxConcurrentMigrations = ContainsKey("tier.max.concurrent.migrations")
                            ? GetInt("tier.max.concurrent.migrations") : null,
                        MigrationIntervalMs = ContainsKey("tier.migration.interval.ms")
                            ? GetLong("tier.migration.interval.ms") : null,
                    }
                    : null,
            };
        }

        // ── Reverse: Build config file from typed objects ─────────────────────

        /// <summary>Create a config file from a <see cref="BeepStreamNodeConfig"/>.</summary>
        public static BeepStreamConfigFile FromNodeConfig(BeepStreamNodeConfig config)
        {
            var cf = new BeepStreamConfigFile();
            if (config.NodeId != null) cf.Set("node.id", config.NodeId);
            cf.Set("node.role", config.Role);
            cf.Set("node.default.partition.count", config.DefaultPartitionCount);
            cf.Set("node.channel.capacity", config.ChannelCapacity);
            cf.Set("node.shutdown.drain.timeout", config.ShutdownDrainTimeout);
            if (config.RetentionSweepInterval.HasValue)
                cf.Set("node.retention.sweep.interval", config.RetentionSweepInterval.Value);

            if (config.DefaultTopicConfig != null)
            {
                if (config.DefaultTopicConfig.RetentionPeriod.HasValue)
                    cf.Set("node.topic.retention.period", config.DefaultTopicConfig.RetentionPeriod.Value);
                if (config.DefaultTopicConfig.MaxSizeBytes.HasValue)
                    cf.Set("node.topic.max.size.bytes", config.DefaultTopicConfig.MaxSizeBytes.Value);
                cf.Set("node.topic.compacted", config.DefaultTopicConfig.IsCompacted);
                cf.Set("node.topic.replication.factor", config.DefaultTopicConfig.ReplicationFactor);
            }

            return cf;
        }

        /// <summary>Create a config file from a <see cref="BeepStreamClusterConfig"/>.</summary>
        public static BeepStreamConfigFile FromClusterConfig(BeepStreamClusterConfig config)
        {
            var cf = new BeepStreamConfigFile();
            if (config.ClusterId != null) cf.Set("cluster.id", config.ClusterId);
            cf.Set("cluster.replication.factor", config.ReplicationFactor);
            cf.Set("cluster.health.check.interval", config.HealthCheckInterval);
            cf.Set("cluster.suspect.threshold", config.SuspectThreshold);
            cf.Set("cluster.node.dead.threshold", config.NodeDeadThreshold);
            cf.Set("cluster.min.nodes", config.MinNodes);
            cf.Set("cluster.auto.failover", config.EnableAutoFailover);
            cf.Set("cluster.assignment.strategy", config.DefaultAssignmentStrategy);
            cf.Set("cluster.session.timeout", config.SessionTimeout);
            cf.Set("cluster.consumer.heartbeat.interval", config.ConsumerHeartbeatInterval);
            cf.Set("cluster.rebalance.timeout", config.RebalanceTimeout);
            cf.Set("cluster.cooperative.rebalance", config.CooperativeRebalanceEnabled);

            // Replication
            if (config.Replication != null)
            {
                cf.Set("replication.factor", config.Replication.ReplicationFactor);
                cf.Set("replication.min.insync.replicas", config.Replication.MinInSyncReplicas);
                cf.Set("replication.acks", config.Replication.DefaultAcks);
                cf.Set("replication.unclean.leader.election", config.Replication.AllowUncleanLeaderElection);
                cf.Set("replication.lag.max.time", config.Replication.ReplicaLagMaxTime);
                cf.Set("replication.fetch.max.bytes", config.Replication.ReplicaFetchMaxBytes);
            }

            // Initial nodes
            for (int i = 0; i < config.InitialNodes.Count; i++)
            {
                var node = config.InitialNodes[i];
                var prefix = $"cluster.nodes.{i}";
                if (node.NodeId != null) cf.Set($"{prefix}.id", node.NodeId);
                cf.Set($"{prefix}.role", node.Role);
                cf.Set($"{prefix}.default.partition.count", node.DefaultPartitionCount);
                cf.Set($"{prefix}.channel.capacity", node.ChannelCapacity);
            }

            return cf;
        }

        /// <summary>Create a config file from a <see cref="TopicDescriptor"/>.</summary>
        public static BeepStreamConfigFile FromTopicDescriptor(TopicDescriptor topic)
        {
            var cf = new BeepStreamConfigFile();
            if (topic.TopicName != null) cf.Set("topic.name", topic.TopicName);
            if (topic.Domain != null) cf.Set("topic.domain", topic.Domain);
            if (topic.Aggregate != null) cf.Set("topic.aggregate", topic.Aggregate);
            if (topic.EventName != null) cf.Set("topic.event.name", topic.EventName);
            cf.Set("topic.schema.version", topic.SchemaMajorVersion);
            cf.Set("topic.partition.count", topic.PartitionCount);
            cf.Set("topic.replication.factor", topic.ReplicationFactor);
            cf.Set("topic.retention.policy", topic.RetentionPolicy ?? "7d");
            if (topic.OwnerService != null) cf.Set("topic.owner.service", topic.OwnerService);
            cf.Set("topic.compacted", topic.IsCompacted);
            cf.Set("topic.tombstone.allowed", topic.IsTombstoneAllowed);
            cf.Set("topic.compatibility.mode", topic.RequiredCompatibilityMode);
            return cf;
        }

        /// <summary>Create a config file from a <see cref="StreamRetryPolicy"/>.</summary>
        public static BeepStreamConfigFile FromRetryPolicy(StreamRetryPolicy policy)
        {
            var cf = new BeepStreamConfigFile();
            cf.Set("retry.max.attempts", policy.MaxAttempts);
            cf.Set("retry.base.delay", policy.BaseDelay);
            cf.Set("retry.backoff.mode", policy.BackoffMode);
            cf.Set("retry.max.delay", policy.MaxDelay);
            if (policy.NonRetryableExceptions?.Length > 0)
                cf.Set("retry.non.retryable.exceptions", string.Join(",", policy.NonRetryableExceptions));
            cf.Set("retry.dead.letter.on.exhaustion", policy.SendToDeadLetterOnExhaustion);
            return cf;
        }

        // ── Merge ─────────────────────────────────────────────────────────────

        /// <summary>Merge another config into this one. Later values win.</summary>
        public void Merge(BeepStreamConfigFile other)
        {
            foreach (var kv in other._properties)
                _properties[kv.Key] = kv.Value;
        }

        /// <summary>Merge multiple config files. Later files override earlier ones.</summary>
        public static BeepStreamConfigFile MergeAll(params BeepStreamConfigFile[] configs)
        {
            var result = new BeepStreamConfigFile();
            foreach (var c in configs)
                result.Merge(c);
            return result;
        }

        // ── Internals ─────────────────────────────────────────────────────────

        private List<BeepStreamNodeConfig> ParseNodeList()
        {
            var nodes = new List<BeepStreamNodeConfig>();
            // Find all cluster.nodes.N.id keys to determine node count
            var nodeIndices = _properties.Keys
                .Where(k => k.StartsWith("cluster.nodes.", StringComparison.OrdinalIgnoreCase) && k.EndsWith(".id", StringComparison.OrdinalIgnoreCase))
                .Select(k =>
                {
                    var parts = k.Split('.');
                    return parts.Length >= 4 && int.TryParse(parts[2], out var idx) ? idx : -1;
                })
                .Where(i => i >= 0)
                .OrderBy(i => i)
                .ToList();

            foreach (var idx in nodeIndices)
            {
                var prefix = $"cluster.nodes.{idx}";
                nodes.Add(new BeepStreamNodeConfig
                {
                    NodeId = GetString($"{prefix}.id"),
                    Role = GetEnum($"{prefix}.role", NodeRole.Broker),
                    DefaultPartitionCount = GetInt($"{prefix}.default.partition.count", 4),
                    ChannelCapacity = GetInt($"{prefix}.channel.capacity", 10_000)
                });
            }

            return nodes;
        }

        internal static TimeSpan ParseDuration(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return TimeSpan.Zero;

            value = value.Trim();

            if (value.EndsWith("ms", StringComparison.OrdinalIgnoreCase))
            {
                if (double.TryParse(value[..^2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var ms))
                    return TimeSpan.FromMilliseconds(ms);
            }
            else if (value.EndsWith("s", StringComparison.OrdinalIgnoreCase) && !value.EndsWith("ms", StringComparison.OrdinalIgnoreCase))
            {
                if (double.TryParse(value[..^1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var s))
                    return TimeSpan.FromSeconds(s);
            }
            else if (value.EndsWith("m", StringComparison.OrdinalIgnoreCase))
            {
                if (double.TryParse(value[..^1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var m))
                    return TimeSpan.FromMinutes(m);
            }
            else if (value.EndsWith("h", StringComparison.OrdinalIgnoreCase))
            {
                if (double.TryParse(value[..^1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var h))
                    return TimeSpan.FromHours(h);
            }
            else if (value.EndsWith("d", StringComparison.OrdinalIgnoreCase))
            {
                if (double.TryParse(value[..^1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                    return TimeSpan.FromDays(d);
            }
            else if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var plainMs))
            {
                return TimeSpan.FromMilliseconds(plainMs);
            }

            throw new FormatException(
                $"Cannot parse duration '{value}'. Use suffixes: ms, s, m, h, d, or plain milliseconds.");
        }

        internal static string FormatDuration(TimeSpan ts)
        {
            if (ts.TotalDays >= 1 && ts.TotalDays == Math.Floor(ts.TotalDays))
                return $"{(int)ts.TotalDays}d";
            if (ts.TotalHours >= 1 && ts.TotalHours == Math.Floor(ts.TotalHours))
                return $"{(int)ts.TotalHours}h";
            if (ts.TotalMinutes >= 1 && ts.TotalMinutes == Math.Floor(ts.TotalMinutes))
                return $"{(int)ts.TotalMinutes}m";
            if (ts.TotalSeconds >= 1 && ts.TotalSeconds == Math.Floor(ts.TotalSeconds))
                return $"{(int)ts.TotalSeconds}s";
            return $"{(int)ts.TotalMilliseconds}ms";
        }
    }
}
