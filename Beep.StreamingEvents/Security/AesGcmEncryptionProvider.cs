using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Security;

/// <summary>
/// AES-256-GCM encryption provider with key versioning.
/// Ciphertext format: [version:4][nonce:12][tag:16][ciphertext:N]
/// </summary>
public sealed class AesGcmEncryptionProvider : IEncryptionProvider
{
    private const int KeySizeBytes   = 32; // AES-256
    private const int NonceSizeBytes = 12; // GCM standard
    private const int TagSizeBytes   = 16; // GCM standard
    private const int HeaderSize     = 4 + NonceSizeBytes + TagSizeBytes; // version + nonce + tag

    private readonly IKeyStore _keyStore;

    public string Algorithm => "AES-256-GCM";

    public AesGcmEncryptionProvider(IKeyStore keyStore)
    {
        _keyStore = keyStore ?? throw new ArgumentNullException(nameof(keyStore));
    }

    public async Task<byte[]> EncryptAsync(byte[] plaintext, string keyId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        if (string.IsNullOrEmpty(keyId)) throw new ArgumentException("Key ID is required.", nameof(keyId));

        int version = await _keyStore.GetCurrentVersionAsync(keyId, ct).ConfigureAwait(false);
        byte[]? key = await _keyStore.GetKeyAsync(keyId, version, ct).ConfigureAwait(false);
        if (key is null) throw new CryptographicException($"Key '{keyId}' v{version} not found.");

        byte[] nonce  = RandomNumberGenerator.GetBytes(NonceSizeBytes);
        byte[] cipher = new byte[plaintext.Length];
        byte[] tag    = new byte[TagSizeBytes];

        using var aes = new AesGcm(key, TagSizeBytes);
        aes.Encrypt(nonce, plaintext, cipher, tag);

        // [version:4][nonce:12][tag:16][ciphertext:N]
        byte[] result = new byte[HeaderSize + cipher.Length];
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(0, 4), version);
        nonce.CopyTo(result.AsSpan(4));
        tag.CopyTo(result.AsSpan(4 + NonceSizeBytes));
        cipher.CopyTo(result.AsSpan(HeaderSize));

        return result;
    }

    public async Task<byte[]> DecryptAsync(byte[] ciphertext, string keyId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ciphertext);
        if (ciphertext.Length < HeaderSize)
            throw new CryptographicException("Ciphertext is too short to contain a valid header.");
        if (string.IsNullOrEmpty(keyId)) throw new ArgumentException("Key ID is required.", nameof(keyId));

        int version   = BinaryPrimitives.ReadInt32BigEndian(ciphertext.AsSpan(0, 4));
        byte[] nonce   = new byte[NonceSizeBytes];
        byte[] tag     = new byte[TagSizeBytes];
        byte[] encrypted = new byte[ciphertext.Length - HeaderSize];
        Buffer.BlockCopy(ciphertext, 4, nonce, 0, NonceSizeBytes);
        Buffer.BlockCopy(ciphertext, 4 + NonceSizeBytes, tag, 0, TagSizeBytes);
        Buffer.BlockCopy(ciphertext, HeaderSize, encrypted, 0, encrypted.Length);

        byte[]? key = await _keyStore.GetKeyAsync(keyId, version, ct).ConfigureAwait(false);
        if (key is null) throw new CryptographicException($"Key '{keyId}' v{version} not found.");

        byte[] plaintext = new byte[encrypted.Length];
        using var aes = new AesGcm(key, TagSizeBytes);
        aes.Decrypt(nonce, encrypted, tag, plaintext);

        return plaintext;
    }

    /// <summary>
    /// Provisions a new key for <paramref name="keyId"/> at version 1.
    /// Throws <see cref="InvalidOperationException"/> if a key already exists.
    /// Use <see cref="RotateKeyAsync"/> to issue subsequent key versions.
    /// </summary>
    public async Task GenerateKeyAsync(string keyId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(keyId)) throw new ArgumentException("Key ID is required.", nameof(keyId));

        int currentVersion = await _keyStore.GetCurrentVersionAsync(keyId, ct).ConfigureAwait(false);
        if (currentVersion > 0)
            throw new InvalidOperationException(
                $"Key '{keyId}' already exists at version {currentVersion}. " +
                "Use RotateKeyAsync to issue a new version.");

        byte[] key = RandomNumberGenerator.GetBytes(KeySizeBytes);
        await _keyStore.StoreKeyAsync(keyId, key, version: 1, ct).ConfigureAwait(false);
    }

    public async Task RotateKeyAsync(string keyId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(keyId)) throw new ArgumentException("Key ID is required.", nameof(keyId));

        int currentVersion = await _keyStore.GetCurrentVersionAsync(keyId, ct).ConfigureAwait(false);
        int newVersion = currentVersion + 1;
        byte[] newKey = RandomNumberGenerator.GetBytes(KeySizeBytes);
        await _keyStore.StoreKeyAsync(keyId, newKey, newVersion, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> ListKeysAsync(CancellationToken ct = default)
    {
        // Delegate to the key store if it supports listing, otherwise return empty.
        if (_keyStore is IKeyStoreListing listing)
            return await listing.ListKeyIdsAsync(ct).ConfigureAwait(false);

        return [];
    }
}

/// <summary>
/// Optional interface for key stores that support listing key IDs.
/// </summary>
public interface IKeyStoreListing
{
    Task<IReadOnlyList<string>> ListKeyIdsAsync(CancellationToken ct = default);
}
