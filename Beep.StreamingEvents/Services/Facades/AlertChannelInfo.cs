namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Lightweight description of a registered alert notification channel.</summary>
public sealed record AlertChannelInfo(
    string Name,
    string ChannelType);
