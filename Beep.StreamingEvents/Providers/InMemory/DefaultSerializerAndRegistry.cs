using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Default JSON serializer implementation of <see cref="IEventSerializer"/>.
    /// Uses <see cref="System.Text.Json"/> with source-gen friendly options.
    /// </summary>
    public sealed class JsonEventSerializer : IEventSerializer
    {
        private readonly JsonSerializerOptions _options;

        public string ContentType => "application/json";

        public JsonEventSerializer(JsonSerializerOptions options = null)
        {
            _options = options ?? new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive  = true,
                DefaultIgnoreCondition       = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
            };
        }

        public ReadOnlyMemory<byte> Serialize<T>(T value) =>
            JsonSerializer.SerializeToUtf8Bytes(value, _options);

        public T Deserialize<T>(ReadOnlySpan<byte> bytes) =>
            JsonSerializer.Deserialize<T>(bytes, _options);

        public async Task SerializeAsync<T>(T value, Stream target, CancellationToken cancellationToken = default) =>
            await JsonSerializer.SerializeAsync(target, value, _options, cancellationToken).ConfigureAwait(false);

        public async Task<T> DeserializeAsync<T>(Stream source, CancellationToken cancellationToken = default) =>
            await JsonSerializer.DeserializeAsync<T>(source, _options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// In-memory schema registry for development and testing.
    /// Production deployments should integrate with a real schema registry (Confluent SR, AWS Glue, etc.).
    /// </summary>
    public sealed class InMemorySchemaRegistry : IEventSchemaRegistry
    {
        private readonly Dictionary<string, SchemaRegistryEntry> _store = new(StringComparer.OrdinalIgnoreCase);

        private static string Key(string eventType, int version) => $"{eventType}::v{version}";

        public Task<SchemaRegistryEntry> GetAsync(string eventType, int version, CancellationToken cancellationToken = default)
        {
            _store.TryGetValue(Key(eventType, version), out var entry);
            return Task.FromResult(entry);
        }

        public Task<string> RegisterAsync(SchemaRegistryEntry entry, CancellationToken cancellationToken = default)
        {
            var schemaId = entry.SchemaId ?? $"{entry.EventType}-v{entry.Version}-{Guid.NewGuid():N}";
            var stamped  = new SchemaRegistryEntry
            {
                SchemaId         = schemaId,
                EventType        = entry.EventType,
                Version          = entry.Version,
                SchemaJson       = entry.SchemaJson,
                ContentType      = entry.ContentType,
                CompatibilityMode = entry.CompatibilityMode,
                RegisteredAt     = DateTime.UtcNow,
                RegisteredBy     = entry.RegisteredBy
            };

            _store[Key(entry.EventType, entry.Version)] = stamped;
            return Task.FromResult(schemaId);
        }

        public Task<SchemaCompatibilityResult> CheckCompatibilityAsync(
            string eventType, string candidateSchemaJson,
            SchemaCompatibilityMode mode, CancellationToken cancellationToken = default)
        {
            // Placeholder: always compatible in in-memory store.
            // Replace with JSON-schema diff logic or Confluent SR compatibility API.
            return Task.FromResult(new SchemaCompatibilityResult { IsCompatible = true });
        }
    }
}
