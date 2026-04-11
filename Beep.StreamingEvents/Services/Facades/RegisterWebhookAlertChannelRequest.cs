namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>Parameters for registering a new webhook alert notification channel.</summary>
public sealed record RegisterWebhookAlertChannelRequest(
    string Name,
    string WebhookUrl);
