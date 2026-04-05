using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>Redis-backed <see cref="ISchemaRegistry"/>.</summary>
    public sealed class RedisSchemaRegistry : ISchemaRegistry
    {
        private readonly IConnectionMultiplexer _mux;
        private IDatabase Db => _mux.GetDatabase();
        private const string CounterKey = "beep:schema:counter";

        public RedisSchemaRegistry(BeepStreamConfigFile config)
            : this(config?.GetString("storage.redis.connection.string", "localhost:6379") ?? "localhost:6379") { }

        public RedisSchemaRegistry(string connectionString)
            => _mux = ConnectionMultiplexer.Connect(connectionString ?? throw new ArgumentNullException(nameof(connectionString)));

        public async Task<SchemaEntry> RegisterSchemaAsync(string subject, string definition, StreamSchemaFormat format, CancellationToken ct = default)
        {
            // Get or increment version for subject
            string versionCounterKey = $"beep:schema:vcount:{subject}";
            int newVersion = (int)(await Db.StringIncrementAsync(versionCounterKey).ConfigureAwait(false));
            long schemaId = await Db.StringIncrementAsync(CounterKey).ConfigureAwait(false);

            var entry = new SchemaEntry { SchemaId=(int)schemaId, Subject=subject, Version=newVersion,
                SchemaDefinition=definition, Format=format, RegisteredAt=DateTimeOffset.UtcNow };

            var json = JsonSerializer.Serialize(entry);
            await Db.StringSetAsync($"beep:schema:id:{schemaId}", json).ConfigureAwait(false);
            await Db.StringSetAsync($"beep:schema:sv:{subject}:{newVersion}", json).ConfigureAwait(false);
            await Db.StringSetAsync($"beep:schema:latest:{subject}", json).ConfigureAwait(false);
            return entry;
        }

        public async Task<SchemaEntry?> GetSchemaByIdAsync(int schemaId, CancellationToken ct = default)
        {
            var json = (string?)(await Db.StringGetAsync($"beep:schema:id:{schemaId}").ConfigureAwait(false));
            return json is null ? null : JsonSerializer.Deserialize<SchemaEntry>(json);
        }

        public async Task<SchemaEntry?> GetLatestSchemaAsync(string subject, CancellationToken ct = default)
        {
            var json = (string?)(await Db.StringGetAsync($"beep:schema:latest:{subject}").ConfigureAwait(false));
            return json is null ? null : JsonSerializer.Deserialize<SchemaEntry>(json);
        }

        public async Task<SchemaEntry?> GetSchemaByVersionAsync(string subject, int version, CancellationToken ct = default)
        {
            var json = (string?)(await Db.StringGetAsync($"beep:schema:sv:{subject}:{version}").ConfigureAwait(false));
            return json is null ? null : JsonSerializer.Deserialize<SchemaEntry>(json);
        }

        public async Task<IReadOnlyList<int>> ListVersionsAsync(string subject, CancellationToken ct = default)
        {
            var countStr = (string?)(await Db.StringGetAsync($"beep:schema:vcount:{subject}").ConfigureAwait(false));
            if (!int.TryParse(countStr, out var count) || count == 0) return Array.Empty<int>();
            var versions = new List<int>(count);
            for (int v = 1; v <= count; v++)
            {
                if (await Db.KeyExistsAsync($"beep:schema:sv:{subject}:{v}").ConfigureAwait(false))
                    versions.Add(v);
            }
            return versions;
        }

        public async Task<SchemaValidationResult> CheckCompatibilityAsync(string subject, string candidateDefinition, SchemaRegistryCompatibilityMode compatibilityMode, CancellationToken ct = default)
        {
            var latest = await GetLatestSchemaAsync(subject, ct).ConfigureAwait(false);
            if (latest is null) return SchemaValidationResult.Compatible(compatibilityMode);
            // Minimal: check no deletion of required fields (placeholder logic)
            return candidateDefinition.Length >= latest.SchemaDefinition.Length
                ? SchemaValidationResult.Compatible(compatibilityMode)
                : SchemaValidationResult.Incompatible(compatibilityMode, new[] { "Candidate schema appears to be missing fields." });
        }

        public async Task DeleteSchemaAsync(string subject, int version, CancellationToken ct = default)
        {
            var json = (string?)(await Db.StringGetAsync($"beep:schema:sv:{subject}:{version}").ConfigureAwait(false));
            if (json is not null)
            {
                var entry = JsonSerializer.Deserialize<SchemaEntry>(json);
                if (entry is not null) await Db.KeyDeleteAsync($"beep:schema:id:{entry.SchemaId}").ConfigureAwait(false);
            }
            await Db.KeyDeleteAsync($"beep:schema:sv:{subject}:{version}").ConfigureAwait(false);
        }

        public async Task SetCompatibilityModeAsync(string subject, SchemaRegistryCompatibilityMode compatibilityMode, CancellationToken ct = default)
            => await Db.StringSetAsync($"beep:schema:compat:{subject}", compatibilityMode.ToString()).ConfigureAwait(false);
    }
}
