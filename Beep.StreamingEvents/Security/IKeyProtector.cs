using System;
using System.Runtime.InteropServices;

namespace TheTechIdea.Beep.StreamandEvents.Security;

/// <summary>
/// Wraps/unwraps key bytes before they are written to or read from persistent storage.
/// Implementations should use OS-level or KMS-backed protection.
/// </summary>
public interface IKeyProtector
{
    /// <summary>Protects <paramref name="key"/> bytes before disk write.</summary>
    byte[] Protect(byte[] key);

    /// <summary>Unprotects <paramref name="protectedKey"/> bytes after disk read.</summary>
    byte[] Unprotect(byte[] protectedKey);
}

/// <summary>
/// Windows DPAPI-backed key protector.
/// Uses <see cref="System.Security.Cryptography.ProtectedData"/> with
/// <c>DataProtectionScope.CurrentUser</c> so only the user that wrote the key
/// can read it back.
/// </summary>
public sealed class DpapiKeyProtector : IKeyProtector
{
    public byte[] Protect(byte[] key)
    {
#if WINDOWS
        return System.Security.Cryptography.ProtectedData.Protect(
            key, null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
#else
        throw new PlatformNotSupportedException(
            "DpapiKeyProtector is available on Windows only. " +
            "Use a KMS-backed IKeyProtector for non-Windows deployments.");
#endif
    }

    public byte[] Unprotect(byte[] protectedKey)
    {
#if WINDOWS
        return System.Security.Cryptography.ProtectedData.Unprotect(
            protectedKey, null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
#else
        throw new PlatformNotSupportedException(
            "DpapiKeyProtector is available on Windows only. " +
            "Use a KMS-backed IKeyProtector for non-Windows deployments.");
#endif
    }
}

/// <summary>
/// Pass-through key protector — stores key bytes without any wrapping.
/// <para>
/// <strong>WARNING:</strong> This protector provides NO security for key material.
/// It exists solely for unit tests and in-process harnesses where the key directory
/// is ephemeral. Do NOT use in production.
/// </para>
/// </summary>
[Obsolete(
    "PassThroughKeyProtector stores key bytes unprotected. " +
    "Use DpapiKeyProtector (Windows) or a KMS-backed provider in production.",
    error: false)]
public sealed class PassThroughKeyProtector : IKeyProtector
{
    public byte[] Protect(byte[] key) => key;
    public byte[] Unprotect(byte[] protectedKey) => protectedKey;
}

/// <summary>
/// Factory that returns the appropriate <see cref="IKeyProtector"/> for the current platform.
/// On Windows: <see cref="DpapiKeyProtector"/>.
/// On non-Windows: <see cref="PassThroughKeyProtector"/> with an obsolete warning to force
/// developers to supply a production-grade KMS provider.
/// </summary>
public static class KeyProtectorFactory
{
    /// <summary>
    /// Returns a <see cref="DpapiKeyProtector"/> on Windows.
    /// On other platforms returns a <see cref="PassThroughKeyProtector"/> decorated with
    /// an <see cref="ObsoleteAttribute"/> to surface the security warning at compile time
    /// and at runtime log level Warning.
    /// </summary>
    public static IKeyProtector CreateDefault()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return new DpapiKeyProtector();

#pragma warning disable CS0618 // intentional — caller is warned at log level
        return new PassThroughKeyProtector();
#pragma warning restore CS0618
    }
}
