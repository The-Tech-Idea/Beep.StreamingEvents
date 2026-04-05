using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

/// <summary>
/// Runtime-discoverable capability entry for the administrative surface.
/// </summary>
public sealed record AdminCapabilityDto
{
    public string Key { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Availability { get; init; } = "Live";
    public bool IsEnabled { get; init; }
    public string Detail { get; init; } = string.Empty;
    public DateTimeOffset EvaluatedAt { get; init; } = DateTimeOffset.UtcNow;
}