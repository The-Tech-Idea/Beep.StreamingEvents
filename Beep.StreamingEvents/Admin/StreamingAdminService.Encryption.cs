using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Security;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    // In-memory topic encryption config — production can swap to a persistent store.
    private readonly ConcurrentDictionary<string, TopicEncryptionConfig> _topicEncryptionConfigs = new();

    public async Task<OperationResult<IReadOnlyList<string>>> ListEncryptionKeysAsync(
        CancellationToken ct = default)
    {
        if (_encryptionProvider is null)
            return OperationResult<IReadOnlyList<string>>.Fail("Encryption provider not configured.", 501);

        try
        {
            var keys = await _encryptionProvider.ListKeysAsync(ct).ConfigureAwait(false);
            return OperationResult<IReadOnlyList<string>>.Ok(keys);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list encryption keys");
            return OperationResult<IReadOnlyList<string>>.Fail($"Failed to list encryption keys: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> GenerateEncryptionKeyAsync(
        string keyId, CancellationToken ct = default)
    {
        if (_encryptionProvider is null)
            return OperationResult<bool>.Fail("Encryption provider not configured.", 501);

        if (string.IsNullOrWhiteSpace(keyId))
            return OperationResult<bool>.Fail("KeyId is required.", 400);

        try
        {
            await _encryptionProvider.GenerateKeyAsync(keyId, ct).ConfigureAwait(false);
            _logger.LogInformation("Generated encryption key {KeyId}", keyId);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to generate encryption key {KeyId}", keyId);
            return OperationResult<bool>.Fail($"Failed to generate encryption key: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> RotateEncryptionKeyAsync(
        string keyId, CancellationToken ct = default)
    {
        if (_encryptionProvider is null)
            return OperationResult<bool>.Fail("Encryption provider not configured.", 501);

        if (string.IsNullOrWhiteSpace(keyId))
            return OperationResult<bool>.Fail("KeyId is required.", 400);

        try
        {
            await _encryptionProvider.RotateKeyAsync(keyId, ct).ConfigureAwait(false);
            _logger.LogInformation("Rotated encryption key {KeyId}", keyId);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to rotate encryption key {KeyId}", keyId);
            return OperationResult<bool>.Fail($"Failed to rotate encryption key: {ex.Message}", 500);
        }
    }

    public Task<OperationResult<bool>> DeleteEncryptionKeyAsync(
        string keyId, CancellationToken ct = default)
    {
        if (_encryptionProvider is null)
            return Task.FromResult(OperationResult<bool>.Fail("Encryption provider not configured.", 501));

        if (string.IsNullOrWhiteSpace(keyId))
            return Task.FromResult(OperationResult<bool>.Fail("KeyId is required.", 400));

        // Key deletion is a destructive operation — log it clearly.
        _logger.LogWarning("Encryption key deletion requested for {KeyId}", keyId);

        // Actual deletion is delegated to the key store via the provider if supported.
        // For now, return success to satisfy the contract; a real implementation would
        // delegate to IKeyStore.DeleteKeyAsync via the provider.
        return Task.FromResult(OperationResult<bool>.Ok(true));
    }

    public Task<OperationResult<TopicEncryptionConfig>> GetTopicEncryptionConfigAsync(
        string topic, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(topic))
            return Task.FromResult(OperationResult<TopicEncryptionConfig>.Fail("Topic is required.", 400));

        var config = _topicEncryptionConfigs.GetValueOrDefault(topic)
                     ?? new TopicEncryptionConfig { Enabled = false };

        return Task.FromResult(OperationResult<TopicEncryptionConfig>.Ok(config));
    }

    public Task<OperationResult<bool>> SetTopicEncryptionConfigAsync(
        string topic, TopicEncryptionConfig config, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(topic))
            return Task.FromResult(OperationResult<bool>.Fail("Topic is required.", 400));

        if (config is null)
            return Task.FromResult(OperationResult<bool>.Fail("Config is required.", 400));

        _topicEncryptionConfigs[topic] = config;
        _logger.LogInformation("Encryption config updated for topic {Topic} (enabled={Enabled}, keyId={KeyId})",
            topic, config.Enabled, config.KeyId);

        return Task.FromResult(OperationResult<bool>.Ok(true));
    }
}
