using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Security;

namespace Beep.StreamingEvents.Web.Web.Services;

public sealed partial class StreamingAdminHttpClient
{
    // ── Key Management ──────────────────────────────────────────────────────

    public Task<OperationResult<IReadOnlyList<string>>> ListEncryptionKeysAsync(CancellationToken ct = default)
        => GetAsync<IReadOnlyList<string>>("/api/v1/security/encryption/keys", ct);

    public Task<OperationResult<bool>> GenerateEncryptionKeyAsync(string keyId, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/v1/security/encryption/keys/{Uri.EscapeDataString(keyId)}", new { }, ct);

    public Task<OperationResult<bool>> RotateEncryptionKeyAsync(string keyId, CancellationToken ct = default)
        => PostAsync<object, bool>($"/api/v1/security/encryption/keys/{Uri.EscapeDataString(keyId)}/rotate", new { }, ct);

    public Task<OperationResult<bool>> DeleteEncryptionKeyAsync(string keyId, CancellationToken ct = default)
        => DeleteAsync($"/api/v1/security/encryption/keys/{Uri.EscapeDataString(keyId)}", ct);

    // ── Per-Topic Encryption Config ─────────────────────────────────────────

    public Task<OperationResult<TopicEncryptionConfig>> GetTopicEncryptionConfigAsync(string topic, CancellationToken ct = default)
        => GetAsync<TopicEncryptionConfig>($"/api/v1/security/encryption/topics/{Uri.EscapeDataString(topic)}", ct);

    public Task<OperationResult<bool>> SetTopicEncryptionConfigAsync(string topic, TopicEncryptionConfig config, CancellationToken ct = default)
        => PutAsync<TopicEncryptionConfig, bool>($"/api/v1/security/encryption/topics/{Uri.EscapeDataString(topic)}", config, ct);
}
