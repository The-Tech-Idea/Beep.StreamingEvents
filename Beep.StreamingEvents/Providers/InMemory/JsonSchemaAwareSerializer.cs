using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// JSON-based implementation of <see cref="ISchemaAwareSerializer{T}"/>.
    /// Serializes payloads using System.Text.Json and prepends the Confluent wire-format header
    /// (magic byte + 4-byte schema ID) via <see cref="SchemaWireFormat"/>.
    /// </summary>
    public sealed class JsonSchemaAwareSerializer<T> : ISchemaAwareSerializer<T>
    {
        private readonly JsonSerializerOptions _options;

        /// <summary>Creates a new instance with optional <see cref="JsonSerializerOptions"/>.</summary>
        public JsonSchemaAwareSerializer(JsonSerializerOptions? options = null)
        {
            _options = options ?? new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
            };
        }

        /// <inheritdoc />
        public string ContentType => "application/json";

        // ── IEventSerializer members ──────────────────────────────────

        /// <inheritdoc />
        public ReadOnlyMemory<byte> Serialize<TValue>(TValue value)
        {
            return JsonSerializer.SerializeToUtf8Bytes(value, _options);
        }

        /// <inheritdoc />
        public TValue Deserialize<TValue>(ReadOnlySpan<byte> bytes)
        {
            return JsonSerializer.Deserialize<TValue>(bytes, _options);
        }

        /// <inheritdoc />
        public async Task SerializeAsync<TValue>(TValue value, Stream target, CancellationToken cancellationToken = default)
        {
            await JsonSerializer.SerializeAsync(target, value, _options, cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<TValue> DeserializeAsync<TValue>(Stream source, CancellationToken cancellationToken = default)
        {
            return await JsonSerializer.DeserializeAsync<TValue>(source, _options, cancellationToken).ConfigureAwait(false);
        }

        // ── ISchemaAwareSerializer<T> members ─────────────────────────

        /// <inheritdoc />
        public async Task<(byte[] Bytes, int SchemaId)> SerializeWithSchemaAsync(
            T value,
            ISchemaRegistry registry,
            string subject,
            CancellationToken cancellationToken = default)
        {
            if (registry is null) throw new ArgumentNullException(nameof(registry));
            if (string.IsNullOrWhiteSpace(subject)) throw new ArgumentException("subject is required.", nameof(subject));

            // Generate JSON schema from the value's type for registration
            var jsonPayload = JsonSerializer.SerializeToUtf8Bytes(value, _options);
            var typeSchema = GenerateSimpleSchema(typeof(T));

            // Register or get existing schema entry
            var entry = await registry.RegisterSchemaAsync(subject, typeSchema, StreamSchemaFormat.Json, cancellationToken).ConfigureAwait(false);

            // Frame: magic byte + schema ID + payload
            var framed = SchemaWireFormat.Frame(entry.SchemaId, jsonPayload);

            return (framed, entry.SchemaId);
        }

        /// <inheritdoc />
        public Task<T> DeserializeWithSchemaAsync(
            ReadOnlyMemory<byte> bytes,
            ISchemaRegistry registry,
            CancellationToken cancellationToken = default)
        {
            // Extract schema ID and payload from wire format
            var (schemaId, payload) = SchemaWireFormat.ReadSchemaId(bytes);

            // Deserialize the JSON payload (schema ID can be used for validation if needed)
            var result = JsonSerializer.Deserialize<T>(payload.Span, _options);
            return Task.FromResult(result);
        }

        /// <summary>Generates a minimal JSON schema string for registration.</summary>
        private static string GenerateSimpleSchema(Type type)
        {
            return $"{{\"type\":\"object\",\"name\":\"{type.Name}\"}}";
        }
    }
}
