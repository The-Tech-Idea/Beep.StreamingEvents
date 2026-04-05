using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── Read DTOs ─────────────────────────────────────────────────────────────────

public sealed record SchemaDto
{
    public string          SchemaId      { get; init; } = string.Empty;
    public string          Subject       { get; init; } = string.Empty;
    public int             Version       { get; init; }
    public string          Format        { get; init; } = string.Empty; // JSON | Avro | Protobuf
    public string          Content       { get; init; } = string.Empty;
    public string          Compatibility { get; init; } = string.Empty; // BACKWARD | FORWARD | FULL | NONE
    public DateTimeOffset? RegisteredAt  { get; init; }
}

public sealed record SchemaValidationResultDto
{
    public bool                    IsValid { get; init; }
    public IReadOnlyList<string>   Errors  { get; init; } = [];
}

// ── Write view models ─────────────────────────────────────────────────────────

public sealed record SchemaRegisterViewModel
{
    public string Subject          { get; set; } = string.Empty;
    public string SchemaDefinition { get; set; } = string.Empty;
    public string Format           { get; set; } = "JSON";
    public string Compatibility    { get; set; } = "BACKWARD";
}
