using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Security;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

// ─────────────────────────────────────────────────────────────────────────────
//  In-memory IKeyStore for testing (no FileKeyStore / no disk I/O)
// ─────────────────────────────────────────────────────────────────────────────

sealed class InMemoryKeyStore : IKeyStore
{
    private readonly ConcurrentDictionary<string, SortedDictionary<int, byte[]>>
        _keys = new(StringComparer.OrdinalIgnoreCase);

    public Task<byte[]?> GetKeyAsync(string keyId, int? version = null, CancellationToken ct = default)
    {
        if (!_keys.TryGetValue(keyId, out var versions))
            return Task.FromResult<byte[]?>(null);

        if (version.HasValue)
            return Task.FromResult<byte[]?>(versions.TryGetValue(version.Value, out var k) ? k : null);

        // latest
        return Task.FromResult<byte[]?>(versions.Count == 0 ? null : versions[versions.Keys.Max()]);
    }

    public Task StoreKeyAsync(string keyId, byte[] key, int version = 1, CancellationToken ct = default)
    {
        _keys.GetOrAdd(keyId, _ => new SortedDictionary<int, byte[]>())[version] = key;
        return Task.CompletedTask;
    }

    public Task DeleteKeyAsync(string keyId, CancellationToken ct = default)
    {
        _keys.TryRemove(keyId, out _);
        return Task.CompletedTask;
    }

    public Task<int> GetCurrentVersionAsync(string keyId, CancellationToken ct = default)
    {
        if (!_keys.TryGetValue(keyId, out var versions) || versions.Count == 0)
            return Task.FromResult(0);
        return Task.FromResult(versions.Keys.Max());
    }
}

// ─────────────────────────────────────────────────────────────────────────────
//  EncryptionRegressionTest
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Regression tests for <see cref="AesGcmEncryptionProvider"/>.
/// </summary>
[Trait("Category", "ExampleRegression")]
public sealed class EncryptionRegressionTest
{
    private readonly InMemoryKeyStore           _keyStore = new();
    private readonly AesGcmEncryptionProvider   _provider;

    public EncryptionRegressionTest()
    {
        _provider = new AesGcmEncryptionProvider(_keyStore);
    }

    [Fact]
    public async Task EncryptDecrypt_RoundTrips()
    {
        // Arrange
        const string keyId     = "key-roundtrip";
        var          plaintext = Encoding.UTF8.GetBytes("Hello, Beep Streaming!");

        await _provider.GenerateKeyAsync(keyId);

        // Act
        byte[] cipher    = await _provider.EncryptAsync(plaintext, keyId);
        byte[] decrypted = await _provider.DecryptAsync(cipher, keyId);

        // Assert
        Assert.Equal(plaintext, decrypted);
    }

    [Fact]
    public async Task RotateKey_VersionIncrements()
    {
        // Arrange
        const string keyId = "key-rotate";
        await _provider.GenerateKeyAsync(keyId);
        int v1 = await _keyStore.GetCurrentVersionAsync(keyId);

        // Act
        await _provider.RotateKeyAsync(keyId);
        int v2 = await _keyStore.GetCurrentVersionAsync(keyId);

        // Assert
        Assert.Equal(1, v1);
        Assert.Equal(2, v2);
        Assert.Equal(v1 + 1, v2);
    }

    [Fact]
    public async Task Decrypt_OldVersionCiphertext_StillDecryptable()
    {
        // Arrange — encrypt with v1
        const string keyId     = "key-old-cipher";
        var          plaintext = Encoding.UTF8.GetBytes("versioned-payload");

        await _provider.GenerateKeyAsync(keyId);
        byte[] cipherV1 = await _provider.EncryptAsync(plaintext, keyId);

        // Rotate to v2
        await _provider.RotateKeyAsync(keyId);

        // Act — decrypt the v1 ciphertext (version is embedded in header)
        byte[] decrypted = await _provider.DecryptAsync(cipherV1, keyId);

        // Assert
        Assert.Equal(plaintext, decrypted);
    }

    [Fact]
    public async Task Encrypt_TwiceSamePlaintext_ProducesDifferentCiphertext()
    {
        // Arrange — GCM uses random nonce → same plaintext never yields same ciphertext
        const string keyId     = "key-nonce";
        var          plaintext = Encoding.UTF8.GetBytes("same-message");

        await _provider.GenerateKeyAsync(keyId);

        // Act
        byte[] c1 = await _provider.EncryptAsync(plaintext, keyId);
        byte[] c2 = await _provider.EncryptAsync(plaintext, keyId);

        // Assert — ciphertexts differ due to random nonce
        Assert.False(c1.AsSpan().SequenceEqual(c2),
            "Two encryptions of the same plaintext must use different nonces and produce different ciphertexts.");
    }
}
