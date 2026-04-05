using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Security;

/// <summary>
/// Pluggable encryption provider for data at rest.
/// Implementations handle encrypt/decrypt + key lifecycle.
/// </summary>
public interface IEncryptionProvider
{
    /// <summary>Algorithm identifier, e.g. "AES-256-GCM".</summary>
    string Algorithm { get; }

    /// <summary>Encrypts plaintext bytes using the specified key.</summary>
    Task<byte[]> EncryptAsync(byte[] plaintext, string keyId, CancellationToken ct = default);

    /// <summary>Decrypts ciphertext bytes using the specified key.</summary>
    Task<byte[]> DecryptAsync(byte[] ciphertext, string keyId, CancellationToken ct = default);

    /// <summary>Generates a new encryption key and stores it under <paramref name="keyId"/>.</summary>
    Task GenerateKeyAsync(string keyId, CancellationToken ct = default);

    /// <summary>Rotates the key: generates a new version while preserving old versions for decryption.</summary>
    Task RotateKeyAsync(string keyId, CancellationToken ct = default);

    /// <summary>Lists all available key identifiers.</summary>
    Task<IReadOnlyList<string>> ListKeysAsync(CancellationToken ct = default);
}
