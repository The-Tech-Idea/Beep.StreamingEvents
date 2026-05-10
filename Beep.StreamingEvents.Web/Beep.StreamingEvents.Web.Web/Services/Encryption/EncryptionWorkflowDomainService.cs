using TheTechIdea.Beep.StreamandEvents.Security;

namespace Beep.StreamingEvents.Web.Web.Services.Encryption;

public interface IEncryptionWorkflowDomainService
{
    IReadOnlyList<string> FilterKeys(IReadOnlyList<string> keys, string searchText);
    string GetKeysEmptyStateMessage(int totalKeyCount, int filteredKeyCount);
    string GetTopicConfigStatus(TopicEncryptionConfig? config);
    string GetSelectedTopicLabel(string? selectedTopic);
    string NormalizeKeyId(string? keyId);
    string? NormalizeTopicName(string? topicName);
    TopicEncryptionConfig BuildTopicConfig(bool enabled, string keyId, string algorithm);
}

public sealed class EncryptionWorkflowDomainService : IEncryptionWorkflowDomainService
{
    public IReadOnlyList<string> FilterKeys(IReadOnlyList<string> keys, string searchText)
        => keys
            .Where(keyId => string.IsNullOrWhiteSpace(searchText)
                || keyId.Contains(searchText, StringComparison.OrdinalIgnoreCase))
            .ToList();

    public string GetKeysEmptyStateMessage(int totalKeyCount, int filteredKeyCount)
        => totalKeyCount == 0
            ? "No encryption keys."
            : filteredKeyCount == 0
                ? "No encryption keys match the current filters."
                : string.Empty;

    public string GetTopicConfigStatus(TopicEncryptionConfig? config)
        => config is null ? "Not loaded" : config.Enabled ? "Enabled" : "Disabled";

    public string GetSelectedTopicLabel(string? selectedTopic)
        => string.IsNullOrWhiteSpace(selectedTopic) ? "—" : selectedTopic;

    public string NormalizeKeyId(string? keyId)
        => keyId?.Trim() ?? string.Empty;

    public string? NormalizeTopicName(string? topicName)
        => string.IsNullOrWhiteSpace(topicName) ? null : topicName.Trim();

    public TopicEncryptionConfig BuildTopicConfig(bool enabled, string keyId, string algorithm)
        => new()
        {
            Enabled = enabled,
            KeyId = keyId,
            Algorithm = algorithm
        };
}