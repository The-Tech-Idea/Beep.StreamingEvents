using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Security;

/// <summary>
/// File-system-backed key store.  Each key version is a separate file:
///   {basePath}/{keyId}/v{version}.key
/// <para>
/// Key bytes are protected by an <see cref="IKeyProtector"/> before being written.
/// The default protector uses Windows DPAPI (<see cref="DpapiKeyProtector"/>) on Windows
/// and a pass-through stub that logs a security warning on other platforms.
/// Supply a KMS-backed <see cref="IKeyProtector"/> for non-Windows production deployments.
/// </para>
/// </summary>
/// <remarks>
/// <para><b>P7-04 G-9 – Read path concurrency:</b> <see cref="GetKeyAsync"/> reads files
/// without acquiring the write lock.  Concurrent reads during <see cref="StoreKeyAsync"/>
/// writes are safe on most local file systems, but the read may see an incomplete file on
/// network-mounted or non-POSIX file systems.</para>
/// </remarks>
public sealed class FileKeyStore : IKeyStore, IKeyStoreListing
{
    private readonly string _basePath;
    private readonly IKeyProtector _protector;
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>
    /// Creates a <see cref="FileKeyStore"/> with the platform-default key protector
    /// (<see cref="KeyProtectorFactory.CreateDefault"/>).
    /// </summary>
    public FileKeyStore(string basePath)
        : this(basePath, KeyProtectorFactory.CreateDefault()) { }

    /// <summary>
    /// Creates a <see cref="FileKeyStore"/> with an explicit <paramref name="protector"/>.
    /// Use this overload in tests (supply <see cref="PassThroughKeyProtector"/>) or in
    /// production with a KMS-backed protector.
    /// </summary>
    public FileKeyStore(string basePath, IKeyProtector protector)
    {
        if (string.IsNullOrWhiteSpace(basePath))
            throw new ArgumentException("Base path is required.", nameof(basePath));

        _basePath  = basePath;
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
        Directory.CreateDirectory(_basePath);
    }

    public Task<byte[]?> GetKeyAsync(string keyId, int? version = null, CancellationToken ct = default)
    {
        string keyDir = KeyDir(keyId);
        if (!Directory.Exists(keyDir))
            return Task.FromResult<byte[]?>(null);

        int ver = version ?? GetLatestVersion(keyDir);
        string path = KeyFilePath(keyDir, ver);
        if (!File.Exists(path))
            return Task.FromResult<byte[]?>(null);

        byte[] raw = File.ReadAllBytes(path);
        byte[] key = _protector.Unprotect(raw);
        return Task.FromResult<byte[]?>(key);
    }

    public async Task StoreKeyAsync(string keyId, byte[] key, int version = 1, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(key);

        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            string keyDir = KeyDir(keyId);
            Directory.CreateDirectory(keyDir);

            string path = KeyFilePath(keyDir, version);
            byte[] protected_ = _protector.Protect(key);
            await File.WriteAllBytesAsync(path, protected_, ct).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    public Task DeleteKeyAsync(string keyId, CancellationToken ct = default)
    {
        string keyDir = KeyDir(keyId);
        if (Directory.Exists(keyDir))
            Directory.Delete(keyDir, recursive: true);
        return Task.CompletedTask;
    }

    public Task<int> GetCurrentVersionAsync(string keyId, CancellationToken ct = default)
    {
        string keyDir = KeyDir(keyId);
        if (!Directory.Exists(keyDir))
            return Task.FromResult(0);

        return Task.FromResult(GetLatestVersion(keyDir));
    }

    public Task<IReadOnlyList<string>> ListKeyIdsAsync(CancellationToken ct = default)
    {
        if (!Directory.Exists(_basePath))
            return Task.FromResult<IReadOnlyList<string>>([]);

        var dirs = Directory.GetDirectories(_basePath)
            .Select(Path.GetFileName)
            .Where(n => n is not null)
            .Cast<string>()
            .ToList();

        return Task.FromResult<IReadOnlyList<string>>(dirs);
    }

    // ── helpers ──────────────────────────────────────────────────────────

    private string KeyDir(string keyId) => Path.Combine(_basePath, SanitiseName(keyId));

    private static string KeyFilePath(string keyDir, int version)
        => Path.Combine(keyDir, $"v{version}.key");

    private static int GetLatestVersion(string keyDir)
    {
        return Directory.GetFiles(keyDir, "v*.key")
            .Select(f =>
            {
                string name = Path.GetFileNameWithoutExtension(f);
                return int.TryParse(name.AsSpan(1), out int v) ? v : 0;
            })
            .DefaultIfEmpty(0)
            .Max();
    }

    private static string SanitiseName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name;
    }

}
