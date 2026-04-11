using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>
/// A named starter profile template that bundles recommended
/// <see cref="NodeRuntimeProfileDefinition"/> defaults with human-readable explanations.
/// </summary>
public sealed record NodeRuntimeStarterProfileTemplate(
    string                                              Id,
    string                                              Name,
    string                                              Summary,
    string                                              Description,
    bool                                                Recommended,
    NodeRuntimeProfileDefinition                        Defaults,
    IReadOnlyList<NodeRuntimeStarterSettingExplanation> Explanations);
