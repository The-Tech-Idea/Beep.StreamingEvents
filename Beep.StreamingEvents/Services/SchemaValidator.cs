using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Validates a JSON payload against a JSON Schema definition.
/// Uses lightweight structural validation via <see cref="JsonDocument"/>:
///  - checks payload is valid JSON
///  - verifies all "required" fields from the schema are present in the payload
///  - validates string enum values if the schema defines an enum
/// </summary>
public static class SchemaValidator
{
    public sealed record ValidationResult(bool IsValid, IReadOnlyList<string> Errors);

    /// <summary>
    /// Validates <paramref name="payloadJson"/> against <paramref name="schemaDefinition"/>.
    /// Only JSON Schema format is supported; Avro and Protobuf return a "not supported" notice.
    /// </summary>
    public static ValidationResult Validate(
        string schemaDefinition,
        string payloadJson,
        StreamSchemaFormat format)
    {
        if (format != StreamSchemaFormat.Json)
            return new ValidationResult(true,
                [$"[info] Payload validation for {format} is not supported in this tool. Skipping."]);

        var errors = new List<string>();

        // Parse payload
        JsonDocument payloadDoc;
        try
        {
            payloadDoc = JsonDocument.Parse(payloadJson);
        }
        catch (JsonException ex)
        {
            return new ValidationResult(false, [$"Payload is not valid JSON: {ex.Message}"]);
        }

        // Parse schema
        JsonDocument schemaDoc;
        try
        {
            schemaDoc = JsonDocument.Parse(schemaDefinition);
        }
        catch (JsonException ex)
        {
            return new ValidationResult(false, [$"Schema is not valid JSON: {ex.Message}"]);
        }

        using (payloadDoc)
        using (schemaDoc)
        {
            var root = payloadDoc.RootElement;

            // ── Required fields ─────────────────────────────────────────────
            if (schemaDoc.RootElement.TryGetProperty("required", out var reqEl)
                && reqEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var req in reqEl.EnumerateArray())
                {
                    var fieldName = req.GetString();
                    if (fieldName is null) continue;
                    if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(fieldName, out _))
                        errors.Add($"$.{fieldName}: required field is missing");
                }
            }

            // ── Per-property type + enum checks ─────────────────────────────
            if (schemaDoc.RootElement.TryGetProperty("properties", out var propsEl)
                && propsEl.ValueKind == JsonValueKind.Object
                && root.ValueKind == JsonValueKind.Object)
            {
                foreach (var schemaProp in propsEl.EnumerateObject())
                {
                    if (!root.TryGetProperty(schemaProp.Name, out var payloadValue))
                        continue; // absence of optional fields is allowed

                    // Type check
                    if (schemaProp.Value.TryGetProperty("type", out var typeEl))
                    {
                        var expectedType = typeEl.GetString();
                        var actualKind   = payloadValue.ValueKind;

                        var typeOk = expectedType switch
                        {
                            "string"  => actualKind == JsonValueKind.String,
                            "number"  => actualKind == JsonValueKind.Number,
                            "integer" => actualKind == JsonValueKind.Number,
                            "boolean" => actualKind is JsonValueKind.True or JsonValueKind.False,
                            "object"  => actualKind == JsonValueKind.Object,
                            "array"   => actualKind == JsonValueKind.Array,
                            "null"    => actualKind == JsonValueKind.Null,
                            _         => true
                        };

                        if (!typeOk)
                            errors.Add($"$.{schemaProp.Name}: expected {expectedType}, got {actualKind.ToString().ToLowerInvariant()}");
                    }

                    // Enum check
                    if (schemaProp.Value.TryGetProperty("enum", out var enumEl)
                        && enumEl.ValueKind == JsonValueKind.Array)
                    {
                        var payloadStr   = payloadValue.ToString();
                        bool enumMatched = enumEl.EnumerateArray()
                            .Any(e => e.ToString() == payloadStr);

                        if (!enumMatched)
                        {
                            var allowed = string.Join(", ", enumEl.EnumerateArray().Select(e => $"\"{e}\""));
                            errors.Add($"$.{schemaProp.Name}: value \"{payloadStr}\" is not in enum [{allowed}]");
                        }
                    }
                }
            }
        }

        return new ValidationResult(errors.Count == 0, errors.AsReadOnly());
    }

    /// <summary>
    /// Quick check that <paramref name="schemaDefinition"/> is syntactically valid for its format.
    /// Returns null on success, or an error message on failure.
    /// </summary>
    public static string? ValidateSchemaSyntax(string schemaDefinition, StreamSchemaFormat format)
    {
        if (format == StreamSchemaFormat.Protobuf)
            return null; // no lightweight proto validation available

        try
        {
            using var _ = JsonDocument.Parse(schemaDefinition);
            return null;
        }
        catch (JsonException ex)
        {
            return $"Schema syntax error: {ex.Message}";
        }
    }
}
