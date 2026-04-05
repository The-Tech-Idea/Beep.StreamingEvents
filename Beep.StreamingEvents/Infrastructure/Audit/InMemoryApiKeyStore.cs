using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;

namespace TheTechIdea.Beep.StreamandEvents.Infrastructure.Audit;

/// <summary>
/// Thread-safe in-memory API key store. Raw keys are never retained after creation.
/// </summary>
public sealed class InMemoryApiKeyStore : IApiKeyStore
{
    private sealed record StoredKey(ApiKeyDto Dto, string KeyHash);

    private readonly ConcurrentDictionary<string, StoredKey> _keys = new();

    public Task<ApiKeyRecord?> ValidateAsync(string rawKey, CancellationToken ct = default)
    {
        var hash = Convert.ToHexString(SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(rawKey)));

        var stored = _keys.Values.FirstOrDefault(k => k.KeyHash == hash);
        if (stored is null)
            return Task.FromResult<ApiKeyRecord?>(null);

        if (stored.Dto.Status == "Revoked")
            return Task.FromResult<ApiKeyRecord?>(null);

        if (stored.Dto.ExpiresAt.HasValue && stored.Dto.ExpiresAt.Value < DateTimeOffset.UtcNow)
            return Task.FromResult<ApiKeyRecord?>(null);

        return Task.FromResult<ApiKeyRecord?>(new ApiKeyRecord
        {
            KeyId       = stored.Dto.KeyId,
            Scopes      = stored.Dto.Scopes?.ToArray() ?? Array.Empty<string>(),
            TenantScope = stored.Dto.TenantScope ?? string.Empty,
            ExpiresAt   = stored.Dto.ExpiresAt,
        });
    }

    public Task<IReadOnlyList<ApiKeyDto>> ListAsync(CancellationToken ct = default)
    {
        IReadOnlyList<ApiKeyDto> list = _keys.Values.Select(s => s.Dto).ToList();
        return Task.FromResult(list);
    }

    public Task<GenerateApiKeyResultDto> CreateAsync(
        GenerateApiKeyModel model, CancellationToken ct = default)
    {
        var keyId    = $"key-{Guid.NewGuid().ToString("N")[..12]}";
        var rawBytes = new byte[32];
        RandomNumberGenerator.Fill(rawBytes);
        var rawKey   = Convert.ToHexString(rawBytes);
        var hash     = Convert.ToHexString(SHA256.HashData(rawBytes));

        var dto = new ApiKeyDto
        {
            KeyId       = keyId,
            Description = model.Description,
            Status      = "Active",
            Scopes      = model.Scopes,
            TenantScope = model.TenantScope,
            CreatedAt   = DateTimeOffset.UtcNow,
            ExpiresAt   = model.ExpiresAt,
        };

        _keys[keyId] = new StoredKey(dto, hash);

        return Task.FromResult(new GenerateApiKeyResultDto
        {
            KeyId       = keyId,
            PlainKey    = rawKey,
            Description = model.Description,
            Scopes      = model.Scopes,
            ExpiresAt   = model.ExpiresAt,
        });
    }

    public Task<bool> RevokeAsync(string keyId, CancellationToken ct = default)
    {
        if (!_keys.TryGetValue(keyId, out var stored))
            return Task.FromResult(false);

        var revoked = stored.Dto with { Status = "Revoked" };
        _keys[keyId] = stored with { Dto = revoked };
        return Task.FromResult(true);
    }
}
