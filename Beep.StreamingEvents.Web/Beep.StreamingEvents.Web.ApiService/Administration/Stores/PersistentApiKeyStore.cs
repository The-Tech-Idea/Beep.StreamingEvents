using System.Security.Cryptography;
using System.Text;
using Beep.StreamingEvents.Web.ApiService.Administration.Db;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace Beep.StreamingEvents.Web.ApiService.Administration.Stores;

/// <summary>SQLite/JSON-backed replacement for InMemoryApiKeyStore.</summary>
public sealed class PersistentApiKeyStore : IApiKeyStore
{
    private readonly IAdminDbContext _db;

    public PersistentApiKeyStore(IAdminDbContext db) => _db = db;

    public Task<IReadOnlyList<ApiKeyDto>> ListAsync(CancellationToken ct = default)
        => _db.ListApiKeysAsync(ct);

    public Task<ApiKeyRecord?> ValidateAsync(string rawKey, CancellationToken ct = default)
    {
        var hash = HashKey(rawKey);
        return _db.ValidateApiKeyAsync(hash, ct);
    }

    public async Task<GenerateApiKeyResultDto> CreateAsync(GenerateApiKeyModel model, CancellationToken ct = default)
    {
        // Generate cryptographically random 32-byte key, base64url-encode
        var rawBytes = RandomNumberGenerator.GetBytes(32);
        var plainKey = Convert.ToBase64String(rawBytes)
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

        var keyId     = Guid.NewGuid().ToString();
        var keyPrefix = plainKey[..8];
        var keyHash   = HashKey(plainKey);

        await _db.UpsertApiKeyAsync(
            id:        keyId,
            name:      model.Description,
            keyPrefix: keyPrefix,
            keyHash:   keyHash,
            scopes:    model.Scopes,
            createdBy: null,
            createdAt: DateTime.UtcNow,
            expiresAt: model.ExpiresAt?.UtcDateTime,
            ct:        ct).ConfigureAwait(false);

        return new GenerateApiKeyResultDto
        {
            KeyId       = keyId,
            PlainKey    = plainKey,
            Description = model.Description,
            Scopes      = model.Scopes,
            ExpiresAt   = model.ExpiresAt,
        };
    }

    public Task<bool> RevokeAsync(string keyId, CancellationToken ct = default)
    {
        _db.RevokeApiKeyAsync(keyId, ct);
        return Task.FromResult(true);
    }

    private static string HashKey(string rawKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawKey));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
