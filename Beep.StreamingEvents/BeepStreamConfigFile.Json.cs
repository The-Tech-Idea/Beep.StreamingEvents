using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Canonical JSON/node-config helpers layered on top of <see cref="BeepStreamConfigFile"/>.
    /// Console and web hosts use these helpers so config persistence and round-trip behavior
    /// live in one core place instead of being reimplemented per app.
    /// </summary>
    public sealed partial class BeepStreamConfigFile
    {
        private static readonly JsonSerializerOptions NodeJsonWriteOptions = new()
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        private static System.Collections.Generic.IReadOnlySet<string> JsonFriendlyKeys => _jsonFriendlyKeys;
        private static System.Collections.Generic.IReadOnlySet<string> NodeRecordStructuredKeys => _nodeRecordStructuredKeys;

        public const int CurrentJsonConfigVersion = 1;

        public static string DefaultNodeConfigFileName => "beep-node.json";

        public static string GetWorkingDirectoryNodeConfigPath()
            => Path.Combine(Environment.CurrentDirectory, DefaultNodeConfigFileName);

        public static string GetUserNodeConfigPath()
            => Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".beep",
                DefaultNodeConfigFileName);

        public static IReadOnlyList<string> GetDefaultNodeConfigSearchPaths()
        {
            var paths = new List<string>
            {
                GetWorkingDirectoryNodeConfigPath(),
                GetUserNodeConfigPath(),
            };

            if (!OperatingSystem.IsWindows())
                paths.Add("/etc/beep/beep-node.json");

            return paths;
        }

        public IReadOnlyDictionary<string, string> ToEnvironmentVariables(string prefix = "BEEP_")
        {
            var environment = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in _properties.OrderBy(kv => NormalizeKey(kv.Key), StringComparer.OrdinalIgnoreCase).ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
                environment[ToEnvironmentVariableName(property.Key, prefix)] = property.Value;

            return environment;
        }

        public static string ToEnvironmentVariableName(string key, string prefix = "BEEP_")
        {
            var normalizedKey = NormalizeKey(key);
            var envKey = string.Join(
                "__",
                normalizedKey
                    .Split('.', StringSplitOptions.RemoveEmptyEntries)
                    .Select(segment => segment.Replace('-', '_').ToUpperInvariant()));

            return string.IsNullOrEmpty(prefix) ? envKey : prefix + envKey;
        }

        public void MergeFrom(BeepStreamConfigFile? other)
        {
            if (other is null)
                return;

            foreach (var kv in other._properties)
                _properties[kv.Key] = kv.Value;
        }

        public BeepStreamConfigFile Clone() => new(_properties);

        public void SetNormalized(string key, string? value)
        {
            var normalizedKey = NormalizeKey(key);
            if (string.IsNullOrWhiteSpace(value))
            {
                Remove(normalizedKey);
                return;
            }

            Set(normalizedKey, value);
        }

        public string? GetStorageConnectionValue(string? providerName = null)
        {
            var normalizedProvider = NormalizeProviderName(providerName ?? GetString("storage.provider") ?? GetString("storage.type"));
            return normalizedProvider switch
            {
                null => null,
                "memory" => null,
                "file" => GetString("storage.file.data.dir"),
                _ => GetString($"storage.{normalizedProvider}.connection.string"),
            };
        }

        public void SetStorageProviderConfiguration(string? providerName, string? connectionOrDataDir = null)
        {
            Remove("storage.provider");
            Remove("storage.file.data.dir");
            Remove("storage.file.segment.max.bytes");
            Remove("storage.file.index.interval");
            Remove("storage.sqlite.connection.string");
            Remove("storage.litedb.connection.string");
            Remove("storage.postgres.connection.string");
            Remove("storage.sqlserver.connection.string");
            Remove("storage.redis.connection.string");

            var normalizedProvider = NormalizeProviderName(providerName);
            if (string.IsNullOrWhiteSpace(normalizedProvider))
                return;

            Set("storage.provider", normalizedProvider);

            if (normalizedProvider.Equals("memory", StringComparison.OrdinalIgnoreCase))
                return;

            if (normalizedProvider.Equals("file", StringComparison.OrdinalIgnoreCase))
            {
                SetNormalized("storage:file:dataDir", connectionOrDataDir);
                return;
            }

            SetNormalized($"storage:{normalizedProvider}:connectionString", connectionOrDataDir);
        }

        public static string NormalizeKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("Configuration key cannot be null or empty.", nameof(key));

            var normalized = CanonicalizeKey(key);
            return normalized switch
            {
                "nodeid" or "node.id" => "node.id",
                "endpoint" or "node.endpoint" or "node.advertised.endpoint" or "advertisedendpoint" => "node.endpoint",
                "displayname" or "display.name" or "node.display.name" => "node.display.name",
                "role" or "node.role" => "node.role",
                "metricsport" or "metrics.port" or "node.metrics.port" => "node.metrics.port",
                "storageprovider" or "storage.provider" => "storage.provider",
                "storage.file.connectionstring" or "storage.file.connection.string" => "storage.file.data.dir",
                "storage.file.datadir" or "storage.file.data.dir" => "storage.file.data.dir",
                "storage.file.segmentmaxbytes" or "storage.file.segment.max.bytes" or "storage.file.segmentsizebytes" or "storage.file.segment.size.bytes" => "storage.file.segment.max.bytes",
                "storage.file.indexinterval" or "storage.file.index.interval" or "storage.file.indexintervalbytes" or "storage.file.index.interval.bytes" => "storage.file.index.interval",
                "storage.sqlite.connectionstring" or "storage.sqlite.connection.string" => "storage.sqlite.connection.string",
                "storage.litedb.connectionstring" or "storage.litedb.connection.string" => "storage.litedb.connection.string",
                "storage.postgres.connectionstring" or "storage.postgres.connection.string" => "storage.postgres.connection.string",
                "storage.sqlserver.connectionstring" or "storage.sqlserver.connection.string" => "storage.sqlserver.connection.string",
                "storage.redis.connectionstring" or "storage.redis.connection.string" => "storage.redis.connection.string",
                "clusterid" or "cluster.id" => "cluster.id",
                "cluster.replicationfactor" or "replicationfactor" or "cluster.replication.factor" => "cluster.replication.factor",
                "cluster.seeds" => "cluster.seeds",
                "cluster.enabled" => "cluster.enabled",
                "http.enabled" => "http.enabled",
                "http.port" => "http.port",
                "http.health" or "http.health.enabled" or "health.enabled" => "http.health.enabled",
                _ => normalized,
            };
        }

        public static string? NormalizeProviderName(string? providerName)
            => NormalizeProviderNameForConfig(providerName);

        public static BeepStreamConfigFile LoadJson(string filePath)
        {
            var (_, text) = ReadConfigText(filePath, nameof(filePath));
            return ParseJson(text);
        }

        public static async Task<BeepStreamConfigFile> LoadJsonAsync(
            string filePath, System.Threading.CancellationToken ct = default)
        {
            var (_, text) = await ReadConfigTextAsync(filePath, nameof(filePath), ct).ConfigureAwait(false);
            return ParseJson(text);
        }

        public static BeepStreamConfigFile ParseJson(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return new BeepStreamConfigFile();

            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });
            return ParseJsonFromDoc(doc);
        }

        internal static BeepStreamConfigFile ParseJsonFromDoc(JsonDocument doc)
        {
            var config = new BeepStreamConfigFile();

            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return config;

            var root = doc.RootElement;
            _ = TryReadConfigVersion(root, out _);

            if (TryGetProperty(root, "properties", out var propertiesElement) && propertiesElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in propertiesElement.EnumerateObject())
                {
                    var value = ConvertJsonValueToString(property.Value);
                    if (value is not null)
                        config.SetNormalized(property.Name, value);
                }
            }

            if (TryGetProperty(root, "nodeId", out var nodeIdElement))
                config.SetNormalized("nodeId", ConvertJsonValueToString(nodeIdElement));

            if (TryGetProperty(root, "endpoint", out var endpointElement))
                config.SetNormalized("endpoint", ConvertJsonValueToString(endpointElement));

            if (TryGetProperty(root, "displayName", out var displayNameElement))
                config.SetNormalized("displayName", ConvertJsonValueToString(displayNameElement));

            if (TryGetProperty(root, "role", out var roleElement))
                config.SetNormalized("role", ConvertJsonValueToString(roleElement));

            if (TryGetProperty(root, "metricsPort", out var metricsPortElement))
            {
                var value = ConvertJsonValueToString(metricsPortElement);
                config.SetNormalized("metricsPort", value);
                config.SetNormalized("http.port", value);
            }

            if (TryGetProperty(root, "storageProvider", out var storageProviderElement))
                config.Set("storage.provider", NormalizeProviderName(ConvertJsonValueToString(storageProviderElement)) ?? "memory");

            if (TryGetProperty(root, "storage", out var storageElement) && storageElement.ValueKind == JsonValueKind.Object)
            {
                if (TryGetProperty(storageElement, "provider", out var storageSectionProviderElement))
                    config.Set("storage.provider", NormalizeProviderName(ConvertJsonValueToString(storageSectionProviderElement)) ?? "memory");

                if (TryGetProperty(storageElement, "dataDirectory", out var dataDirectoryElement)
                    || TryGetProperty(storageElement, "dataDir", out dataDirectoryElement))
                {
                    config.SetNormalized("storage:file:dataDir", ConvertJsonValueToString(dataDirectoryElement));
                }

                if (TryGetProperty(storageElement, "segmentSizeBytes", out var segmentSizeElement)
                    || TryGetProperty(storageElement, "segmentMaxBytes", out segmentSizeElement))
                {
                    config.SetNormalized("storage:file:segmentMaxBytes", ConvertJsonValueToString(segmentSizeElement));
                }

                if (TryGetProperty(storageElement, "indexIntervalBytes", out var indexIntervalElement)
                    || TryGetProperty(storageElement, "indexInterval", out indexIntervalElement))
                {
                    config.SetNormalized("storage:file:indexInterval", ConvertJsonValueToString(indexIntervalElement));
                }

                ParseStorageConnection(storageElement, config, "file", "dataDir");
                ParseStorageConnection(storageElement, config, "sqlite", "connectionString");
                ParseStorageConnection(storageElement, config, "litedb", "connectionString");
                ParseStorageConnection(storageElement, config, "postgres", "connectionString");
                ParseStorageConnection(storageElement, config, "sqlserver", "connectionString");
                ParseStorageConnection(storageElement, config, "redis", "connectionString");
            }

            if (TryGetProperty(root, "cluster", out var clusterElement) && clusterElement.ValueKind == JsonValueKind.Object)
            {
                if (TryGetProperty(clusterElement, "id", out var clusterIdElement))
                    config.SetNormalized("cluster.id", ConvertJsonValueToString(clusterIdElement));

                if (TryGetProperty(clusterElement, "enabled", out var clusterEnabledElement))
                    config.SetNormalized("cluster.enabled", ConvertJsonValueToString(clusterEnabledElement));

                if (TryGetProperty(clusterElement, "seeds", out var seedsElement))
                    config.SetNormalized("cluster.seeds", ReadStringList(seedsElement));

                if (TryGetProperty(clusterElement, "replicationFactor", out var replicationElement))
                    config.SetNormalized("cluster.replicationFactor", ConvertJsonValueToString(replicationElement));
            }

            if (TryGetProperty(root, "http", out var httpElement) && httpElement.ValueKind == JsonValueKind.Object)
            {
                if (TryGetProperty(httpElement, "enabled", out var httpEnabledElement))
                    config.SetNormalized("http.enabled", ConvertJsonValueToString(httpEnabledElement));

                if (TryGetProperty(httpElement, "port", out var httpPortElement))
                {
                    var value = ConvertJsonValueToString(httpPortElement);
                    config.SetNormalized("http.port", value);
                    if (!config.ContainsKey("node.metrics.port"))
                        config.SetNormalized("metricsPort", value);
                }

                if (TryGetProperty(httpElement, "health", out var healthElement))
                    config.SetNormalized("http.health", ConvertJsonValueToString(healthElement));
            }

            return config;
        }

        public string ToJson()
        {
            var doc = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

            doc["configVersion"] = CurrentJsonConfigVersion;

            AddIfNotNull(doc, "nodeId", GetString("node.id"));
            AddIfNotNull(doc, "endpoint", GetString("node.endpoint"));
            AddIfNotNull(doc, "displayName", GetString("node.display.name"));
            AddIfNotNull(doc, "role", GetString("node.role"));

            var metricsPort = GetString("node.metrics.port") ?? GetString("http.port");
            if (!string.IsNullOrWhiteSpace(metricsPort) && int.TryParse(metricsPort, out var metricsPortValue))
                doc["metricsPort"] = metricsPortValue;

            var storageProvider = NormalizeProviderName(GetString("storage.provider") ?? GetString("storage.type"));
            AddIfNotNull(doc, "storageProvider", storageProvider);

            var storageSection = BuildStorageSection();
            if (storageSection.Count > 0)
                doc["storage"] = storageSection;

            var clusterSection = BuildClusterSection();
            if (clusterSection.Count > 0)
                doc["cluster"] = clusterSection;

            var httpSection = BuildHttpSection(metricsPort);
            if (httpSection.Count > 0)
                doc["http"] = httpSection;

            var properties = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in _properties.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (!JsonFriendlyKeys.Contains(NormalizeKey(kv.Key)))
                    properties[kv.Key] = kv.Value;
            }

            if (properties.Count > 0)
                doc["properties"] = properties;

            return JsonSerializer.Serialize(doc, NodeJsonWriteOptions);
        }

        public void SaveJson(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("File path cannot be null or empty.", nameof(filePath));

            var outputPath = Path.GetFullPath(filePath);
            var dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllText(outputPath, ToJson(), Encoding.UTF8);
            RestrictUnixPermissions(outputPath);
        }

        public async Task SaveJsonAsync(string filePath, System.Threading.CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("File path cannot be null or empty.", nameof(filePath));

            var outputPath = Path.GetFullPath(filePath);
            var dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var tempPath = outputPath + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                await File.WriteAllTextAsync(tempPath, ToJson(), Encoding.UTF8, ct).ConfigureAwait(false);
                File.Move(tempPath, outputPath, overwrite: true);
                RestrictUnixPermissions(outputPath);
            }
            finally
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
        }

        public NodeConfigRecord ToNodeConfigRecord(string? nodeId = null)
        {
            var storageProvider = NormalizeProviderName(GetString("storage.provider") ?? GetString("storage.type"));
            var extras = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var kv in _properties)
            {
                if (!NodeRecordStructuredKeys.Contains(NormalizeKey(kv.Key)))
                    extras[kv.Key] = kv.Value;
            }

            return new NodeConfigRecord
            {
                NodeId = GetString("node.id") ?? nodeId,
                ClusterId = GetString("cluster.id"),
                RoleKind = ContainsKey("node.role")
                    ? GetEnum("node.role", NodeRole.Broker)
                    : null,
                AdvertisedEndpoint = GetString("node.endpoint"),
                Port = GetInt("node.metrics.port", GetInt("http.port")),
                StorageProvider = storageProvider,
                StorageDataDir = GetString("storage.file.data.dir"),
                StorageConnectionString = storageProvider switch
                {
                    "sqlite" => GetString("storage.sqlite.connection.string"),
                    "litedb" => GetString("storage.litedb.connection.string"),
                    "postgres" => GetString("storage.postgres.connection.string"),
                    "sqlserver" => GetString("storage.sqlserver.connection.string"),
                    "redis" => GetString("storage.redis.connection.string"),
                    _ => null,
                },
                ClusterSeeds = GetString("cluster.seeds"),
                ReplicationFactor = GetInt("cluster.replication.factor", 1),
                Extra = extras.Count > 0 ? extras : null,
            };
        }

        public static BeepStreamConfigFile FromNodeConfigRecord(NodeConfigRecord record)
        {
            ArgumentNullException.ThrowIfNull(record);

            var config = new BeepStreamConfigFile();
            if (record.Extra is not null)
            {
                foreach (var kv in record.Extra)
                    config.SetNormalized(kv.Key, kv.Value);
            }

            config.SetNormalized("nodeId", record.NodeId);
            config.SetNormalized("cluster.id", record.ClusterId);
            config.SetNormalized("endpoint", record.AdvertisedEndpoint);
            if (record.RoleKind is { } roleKind)
                config.Set("node.role", roleKind);
            else
                config.SetNormalized("role", record.Role);

            if (record.Port > 0)
            {
                config.Set("node.metrics.port", record.Port);
                config.Set("http.port", record.Port);
                config.Set("http.enabled", true);
            }

            var storageProvider = NormalizeProviderName(record.StorageProvider);
            if (!string.IsNullOrWhiteSpace(storageProvider))
                config.Set("storage.provider", storageProvider);

            switch (storageProvider)
            {
                case "file":
                    var fileDataDir = string.IsNullOrWhiteSpace(record.StorageDataDir)
                        ? record.StorageConnectionString
                        : record.StorageDataDir;
                    if (!string.IsNullOrWhiteSpace(fileDataDir))
                        config.SetNormalized("storage:file:dataDir", fileDataDir);
                    break;
                case "sqlite":
                    if (!string.IsNullOrWhiteSpace(record.StorageConnectionString))
                        config.SetNormalized("storage:sqlite:connectionString", record.StorageConnectionString);
                    break;
                case "litedb":
                    if (!string.IsNullOrWhiteSpace(record.StorageConnectionString))
                        config.SetNormalized("storage:litedb:connectionString", record.StorageConnectionString);
                    break;
                case "postgres":
                    if (!string.IsNullOrWhiteSpace(record.StorageConnectionString))
                        config.SetNormalized("storage:postgres:connectionString", record.StorageConnectionString);
                    break;
                case "sqlserver":
                    if (!string.IsNullOrWhiteSpace(record.StorageConnectionString))
                        config.SetNormalized("storage:sqlserver:connectionString", record.StorageConnectionString);
                    break;
                case "redis":
                    if (!string.IsNullOrWhiteSpace(record.StorageConnectionString))
                        config.SetNormalized("storage:redis:connectionString", record.StorageConnectionString);
                    break;
            }

            if (!string.IsNullOrWhiteSpace(record.ClusterSeeds))
            {
                config.Set("cluster.enabled", true);
                config.Set("cluster.seeds", record.ClusterSeeds);
                config.Set("cluster.replication.factor", record.ReplicationFactor);
            }

            return config;
        }

        private static void AddIfNotNull(IDictionary<string, object?> doc, string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                doc[key] = value;
        }

        private static Dictionary<string, object?> BuildStorageSection(BeepStreamConfigFile config)
        {
            var storage = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

            AddIfNotNull(storage, "provider", NormalizeProviderName(config.GetString("storage.provider") ?? config.GetString("storage.type")));
            AddIfNotNull(storage, "dataDirectory", config.GetString("storage.file.data.dir"));
            AddStorageNumber(storage, "segmentSizeBytes", config.GetString("storage.file.segment.max.bytes"));
            AddStorageNumber(storage, "indexIntervalBytes", config.GetString("storage.file.index.interval"));

            AddFileStorageSection(storage, config);
            AddStorageSection(storage, "sqlite", "connectionString", config.GetString("storage.sqlite.connection.string"));
            AddStorageSection(storage, "litedb", "connectionString", config.GetString("storage.litedb.connection.string"));
            AddStorageSection(storage, "postgres", "connectionString", config.GetString("storage.postgres.connection.string"));
            AddStorageSection(storage, "sqlserver", "connectionString", config.GetString("storage.sqlserver.connection.string"));
            AddStorageSection(storage, "redis", "connectionString", config.GetString("storage.redis.connection.string"));

            return storage;
        }

        private Dictionary<string, object?> BuildStorageSection() => BuildStorageSection(this);

        private Dictionary<string, object?> BuildClusterSection()
        {
            var cluster = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            AddIfNotNull(cluster, "id", GetString("cluster.id"));

            if (ContainsKey("cluster.enabled"))
                cluster["enabled"] = GetBool("cluster.enabled");

            var seeds = GetStringList("cluster.seeds");
            if (seeds.Length > 0)
                cluster["seeds"] = seeds;

            if (ContainsKey("cluster.replication.factor"))
                cluster["replicationFactor"] = GetInt("cluster.replication.factor", 1);

            return cluster;
        }

        private Dictionary<string, object?> BuildHttpSection(string? portValue)
        {
            var http = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            if (ContainsKey("http.enabled"))
                http["enabled"] = GetBool("http.enabled");
            else if (!string.IsNullOrWhiteSpace(portValue))
                http["enabled"] = true;

            if (!string.IsNullOrWhiteSpace(portValue) && int.TryParse(portValue, out var port))
                http["port"] = port;

            if (ContainsKey("http.health.enabled"))
                http["health"] = GetBool("http.health.enabled");

            return http;
        }

        private static void AddFileStorageSection(IDictionary<string, object?> storage, BeepStreamConfigFile config)
        {
            var file = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

            AddIfNotNull(file, "dataDir", config.GetString("storage.file.data.dir"));
            AddStorageNumber(file, "segmentMaxBytes", config.GetString("storage.file.segment.max.bytes"));
            AddStorageNumber(file, "indexInterval", config.GetString("storage.file.index.interval"));

            if (file.Count > 0)
                storage["file"] = file;
        }

        private static void AddStorageNumber(IDictionary<string, object?> storage, string field, string? rawValue)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
                return;

            if (long.TryParse(rawValue, out var value))
                storage[field] = value;
        }

        private static void AddStorageSection(IDictionary<string, object?> storage, string provider, string field, string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            storage[provider] = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                [field] = value,
            };
        }

        private static void ParseStorageConnection(JsonElement storageElement, BeepStreamConfigFile config, string provider, string field)
        {
            if (!TryGetProperty(storageElement, provider, out var providerElement) || providerElement.ValueKind != JsonValueKind.Object)
                return;

            if (!TryGetProperty(providerElement, field, out var valueElement))
            {
                if (!provider.Equals("file", StringComparison.OrdinalIgnoreCase)
                    || !TryGetProperty(providerElement, "connectionString", out valueElement))
                {
                    return;
                }
            }

            var value = ConvertJsonValueToString(valueElement);
            if (string.IsNullOrWhiteSpace(value))
                return;

            if (provider.Equals("file", StringComparison.OrdinalIgnoreCase))
            {
                config.SetNormalized("storage:file:dataDir", value);
                if (TryGetProperty(providerElement, "segmentMaxBytes", out var segmentMaxBytesElement)
                    || TryGetProperty(providerElement, "segmentSizeBytes", out segmentMaxBytesElement))
                {
                    config.SetNormalized("storage:file:segmentMaxBytes", ConvertJsonValueToString(segmentMaxBytesElement));
                }

                if (TryGetProperty(providerElement, "indexInterval", out var indexIntervalElement)
                    || TryGetProperty(providerElement, "indexIntervalBytes", out indexIntervalElement))
                {
                    config.SetNormalized("storage:file:indexInterval", ConvertJsonValueToString(indexIntervalElement));
                }
            }
            else
            {
                config.SetNormalized($"storage:{provider}:connectionString", value);
            }
        }

        private static bool TryGetProperty(JsonElement element, string propertyName, out JsonElement value)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }

            value = default;
            return false;
        }

        private static string? ConvertJsonValueToString(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.String => value.GetString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Number => value.ToString(),
            JsonValueKind.Array => ReadStringList(value),
            _ => value.ToString(),
        };

        private static string? ReadStringList(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Array)
            {
                var items = value.EnumerateArray()
                    .Select(ConvertJsonValueToString)
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .ToArray();
                return items.Length == 0 ? null : string.Join(",", items!);
            }

            return ConvertJsonValueToString(value);
        }

        private static bool TryReadConfigVersion(JsonElement root, out int version)
        {
            version = 0;
            if (!TryGetProperty(root, "configVersion", out var versionElement))
                return false;

            if (versionElement.ValueKind == JsonValueKind.Number)
                return versionElement.TryGetInt32(out version);

            if (versionElement.ValueKind == JsonValueKind.String)
                return int.TryParse(versionElement.GetString(), out version);

            return false;
        }

        private static string CanonicalizeKey(string key)
        {
            var builder = new StringBuilder(key.Length + 8);

            foreach (var ch in key.Trim())
            {
                if (char.IsWhiteSpace(ch) || ch is ':' or '_' or '-' or '/')
                {
                    if (builder.Length > 0 && builder[^1] != '.')
                        builder.Append('.');
                    continue;
                }

                if (ch == '.')
                {
                    if (builder.Length > 0 && builder[^1] != '.')
                        builder.Append('.');
                    continue;
                }

                if (char.IsUpper(ch))
                {
                    if (builder.Length > 0 && builder[^1] != '.' && (char.IsLower(builder[^1]) || char.IsDigit(builder[^1])))
                        builder.Append('.');
                    builder.Append(char.ToLowerInvariant(ch));
                    continue;
                }

                builder.Append(char.ToLowerInvariant(ch));
            }

            return builder.ToString().Trim('.');
        }

        private static void RestrictUnixPermissions(string outputPath)
        {
            if (OperatingSystem.IsWindows())
                return;

            try
            {
                File.SetUnixFileMode(outputPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            catch
            {
                // Best effort only; some file systems do not support Unix file modes.
            }
        }
    }
}