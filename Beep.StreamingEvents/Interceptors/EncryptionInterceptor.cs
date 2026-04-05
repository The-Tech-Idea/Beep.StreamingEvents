using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Security;

/// <summary>
/// Transparent encryption interceptor that encrypts payloads on the produce path
/// and decrypts on the consume path using per-topic <see cref="TopicEncryptionConfig"/>.
/// <para>
/// <b>Produce path</b>: reads raw payload bytes from <c>context.Metadata["payloadBytes"]</c>,
/// encrypts them, and replaces the metadata value.  Stamps the key ID header.
/// Runs at Order 90 — after most other interceptors but before final publish.
/// </para>
/// <para>
/// <b>Consume path</b>: reads encrypted payload bytes from <c>context.Metadata["payloadBytes"]</c>,
/// decrypts using the key ID from the header, and replaces the metadata value.
/// Runs at Order -90 — early in the consume pipeline before business handlers.
/// </para>
/// </summary>
/// <remarks>
/// <para><b>R3-P5-02 G-2 — mutable singleton config:</b>
/// <see cref="SetTopicConfig"/> mutates the internal <c>ConcurrentDictionary</c>.
/// If this interceptor is registered as a singleton and topic configs are updated
/// mid-flight, some publishes may see old config and some new (not atomic).
/// Consider reading config from <c>IOptionsMonitor&lt;EncryptionConfig&gt;</c>
/// for safe hot-reload in production.</para>
/// </remarks>
public sealed class EncryptionProducerInterceptor : IProducerInterceptor
{
    private readonly IEncryptionProvider _encryption;
    private readonly ConcurrentDictionary<string, TopicEncryptionConfig> _topicConfigs;

    /// <summary>High order — runs late, just before publish.</summary>
    public int Order => 90;

    public EncryptionProducerInterceptor(
        IEncryptionProvider encryption,
        ConcurrentDictionary<string, TopicEncryptionConfig>? topicConfigs = null)
    {
        _encryption   = encryption ?? throw new ArgumentNullException(nameof(encryption));
        _topicConfigs = topicConfigs ?? new ConcurrentDictionary<string, TopicEncryptionConfig>();
    }

    /// <summary>Registers or updates encryption config for a topic.</summary>
    public void SetTopicConfig(string topic, TopicEncryptionConfig config)
        => _topicConfigs[topic] = config;

    public async Task OnBeforePublishAsync(
        IStreamInterceptorContext context,
        CancellationToken cancellationToken)
    {
        // Determine topic from headers.
        if (!context.Headers.TryGetValue(StreamHeaderNames.EventType, out var topic) ||
            string.IsNullOrEmpty(topic))
            return;

        if (!_topicConfigs.TryGetValue(topic, out var config) || !config.Enabled)
            return;

        if (!context.Metadata.TryGetValue("payloadBytes", out var raw) || raw is not byte[] payload || payload.Length == 0)
            return;

        byte[] encrypted = await _encryption.EncryptAsync(payload, config.KeyId, cancellationToken)
            .ConfigureAwait(false);

        context.SetMetadata("payloadBytes", encrypted);
        context.Headers[EncryptionHeaderNames.EncryptedKeyId]  = config.KeyId;
        context.Headers[EncryptionHeaderNames.EncryptionAlg]   = config.Algorithm;
        context.SetMetadata("encryptionApplied", true);
    }

    public Task OnAfterPublishAsync(
        IStreamInterceptorContext context,
        PublishResult result,
        CancellationToken cancellationToken)
        => Task.CompletedTask;
}

/// <summary>
/// Consumer-side decryption interceptor.
/// Runs early (Order = -90) so business handlers receive plaintext.
/// </summary>
public sealed class EncryptionConsumerInterceptor : IConsumerInterceptor
{
    private readonly IEncryptionProvider _encryption;

    /// <summary>Low order — runs early before business logic.</summary>
    public int Order => -90;

    public EncryptionConsumerInterceptor(IEncryptionProvider encryption)
    {
        _encryption = encryption ?? throw new ArgumentNullException(nameof(encryption));
    }

    public async Task OnBeforeHandleAsync(
        IStreamInterceptorContext context,
        CancellationToken cancellationToken)
    {
        if (!context.Headers.TryGetValue(EncryptionHeaderNames.EncryptedKeyId, out var keyId) ||
            string.IsNullOrEmpty(keyId))
            return;

        if (!context.Metadata.TryGetValue("payloadBytes", out var raw) || raw is not byte[] encrypted || encrypted.Length == 0)
            return;

        byte[] decrypted = await _encryption.DecryptAsync(encrypted, keyId, cancellationToken)
            .ConfigureAwait(false);

        context.SetMetadata("payloadBytes", decrypted);
        context.SetMetadata("decryptionApplied", true);
    }

    public Task OnAfterHandleAsync(
        IStreamInterceptorContext context,
        EventProcessingResult result,
        CancellationToken cancellationToken)
        => Task.CompletedTask;
}

/// <summary>
/// Header names used by the encryption interceptors.
/// </summary>
public static class EncryptionHeaderNames
{
    /// <summary>The key ID used to encrypt this message's payload.</summary>
    public const string EncryptedKeyId = "x-encrypted-key-id";

    /// <summary>The encryption algorithm used.</summary>
    public const string EncryptionAlg = "x-encryption-alg";
}
