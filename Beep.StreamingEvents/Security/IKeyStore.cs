using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Security;

/// <summary>
/// Persistent store for encryption key material.
/// Implementations may use file system, Key Vault, AWS KMS, etc.
/// </summary>
public interface IKeyStore
{
    /// <summary>Retrieves the raw key bytes for the given key ID and optional version.</summary>
    Task<byte[]?> GetKeyAsync(string keyId, int? version = null, CancellationToken ct = default);

    /// <summary>Stores raw key bytes under the given key ID and version.</summary>
    Task StoreKeyAsync(string keyId, byte[] key, int version = 1, CancellationToken ct = default);

    /// <summary>Deletes all versions of the specified key.</summary>
    Task DeleteKeyAsync(string keyId, CancellationToken ct = default);

    /// <summary>Returns the latest (current) version number for the given key ID.</summary>
    Task<int> GetCurrentVersionAsync(string keyId, CancellationToken ct = default);
}
