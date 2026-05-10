using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Security;

namespace Beep.StreamingEvents.Web.Web.Services.Encryption;

public interface IEncryptionPageService
{
    Task<EncryptionKeysLoadResult> LoadKeysAsync();
    Task<EncryptionCommandResult> GenerateKeyAsync(string keyId);
    Task<EncryptionCommandResult> RotateKeyAsync(string keyId);
    Task<EncryptionCommandResult> DeleteKeyAsync(string keyId);
    Task<EncryptionTopicConfigLoadResult> LoadTopicConfigAsync(string topicName);
    Task<EncryptionCommandResult> SaveTopicConfigAsync(string topicName, TopicEncryptionConfig config);
}

public sealed class EncryptionPageService(IStreamingAdminClient adminClient) : IEncryptionPageService
{
    public async Task<EncryptionKeysLoadResult> LoadKeysAsync()
    {
        var result = await adminClient.ListEncryptionKeysAsync().ConfigureAwait(false);
        return result.IsSuccess && result.Value is not null
            ? new EncryptionKeysLoadResult(true, result.Value, null)
            : new EncryptionKeysLoadResult(false, [], result.ErrorMessage ?? "Failed to load encryption keys");
    }

    public async Task<EncryptionCommandResult> GenerateKeyAsync(string keyId)
    {
        var result = await adminClient.GenerateEncryptionKeyAsync(keyId).ConfigureAwait(false);
        return result.IsSuccess
            ? new EncryptionCommandResult(true, null)
            : new EncryptionCommandResult(false, result.ErrorMessage ?? "Failed to generate encryption key");
    }

    public async Task<EncryptionCommandResult> RotateKeyAsync(string keyId)
    {
        var result = await adminClient.RotateEncryptionKeyAsync(keyId).ConfigureAwait(false);
        return result.IsSuccess
            ? new EncryptionCommandResult(true, null)
            : new EncryptionCommandResult(false, result.ErrorMessage ?? "Failed to rotate encryption key");
    }

    public async Task<EncryptionCommandResult> DeleteKeyAsync(string keyId)
    {
        var result = await adminClient.DeleteEncryptionKeyAsync(keyId).ConfigureAwait(false);
        return result.IsSuccess
            ? new EncryptionCommandResult(true, null)
            : new EncryptionCommandResult(false, result.ErrorMessage ?? "Failed to delete encryption key");
    }

    public async Task<EncryptionTopicConfigLoadResult> LoadTopicConfigAsync(string topicName)
    {
        var result = await adminClient.GetTopicEncryptionConfigAsync(topicName).ConfigureAwait(false);
        return result.IsSuccess && result.Value is not null
            ? new EncryptionTopicConfigLoadResult(true, topicName, result.Value, null)
            : new EncryptionTopicConfigLoadResult(false, null, null, result.ErrorMessage ?? "Failed to load topic encryption config");
    }

    public async Task<EncryptionCommandResult> SaveTopicConfigAsync(string topicName, TopicEncryptionConfig config)
    {
        var result = await adminClient.SetTopicEncryptionConfigAsync(topicName, config).ConfigureAwait(false);
        return result.IsSuccess
            ? new EncryptionCommandResult(true, null)
            : new EncryptionCommandResult(false, result.ErrorMessage ?? "Failed to save topic encryption config");
    }
}

public sealed record EncryptionKeysLoadResult(bool Succeeded, IReadOnlyList<string> Keys, string? ErrorMessage);

public sealed record EncryptionTopicConfigLoadResult(bool Succeeded, string? SelectedTopic, TopicEncryptionConfig? Config, string? ErrorMessage);

public sealed record EncryptionCommandResult(bool Succeeded, string? ErrorMessage);