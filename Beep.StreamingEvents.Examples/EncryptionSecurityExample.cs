// ============================================================================
// Example: Encryption & Security — AES-256-GCM, OIDC, Auth Middleware
// ============================================================================
// Demonstrates end-to-end message encryption using AES-256-GCM with a
// file-based key store, OIDC token validation, and integrating the
// StreamAuthMiddleware into a publish/consume pipeline.
//
// Key classes: AesGcmEncryptionProvider, FileKeyStore, IEncryptionProvider,
//              OidcTokenValidator, StreamAuthMiddleware, StreamIdentity
//
// Config file: encryption.properties
// ============================================================================

using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Security;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class EncryptionSecurityExample
    {
        public static async Task RunAsync()
        {
            Console.WriteLine("=== Encryption & Security Example ===\n");

            // ── 1. Set up file-based key store ────────────────────────────────
            Console.WriteLine("--- File Key Store ---");
            var keyDir = Path.Combine(Path.GetTempPath(), "beep-keys-demo");
            Directory.CreateDirectory(keyDir);

            var keyStore = new FileKeyStore(keyDir);

            // Store a 256-bit key
            var keyId = "orders-key-v1";
            var keyBytes = new byte[32]; // 256-bit key
            new Random(42).NextBytes(keyBytes);
            await keyStore.StoreKeyAsync(keyId, keyBytes);

            var currentVersion = await keyStore.GetCurrentVersionAsync(keyId);
            Console.WriteLine($"  Key '{keyId}' stored, version={currentVersion}");

            // Retrieve and verify
            var retrieved = await keyStore.GetKeyAsync(keyId);
            Console.WriteLine($"  Key retrieved: {retrieved?.Length} bytes\n");

            // ── 2. AES-256-GCM encryption ─────────────────────────────────────
            Console.WriteLine("--- AES-256-GCM Encryption ---");
            var encryption = new AesGcmEncryptionProvider(keyStore);
            Console.WriteLine($"  Algorithm: {encryption.Algorithm}");

            var plaintext = Encoding.UTF8.GetBytes("{\"orderId\":\"ORD-42\",\"amount\":299.99}");
            Console.WriteLine($"  Plaintext: {Encoding.UTF8.GetString(plaintext)}");

            // Encrypt
            var ciphertext = await encryption.EncryptAsync(plaintext, keyId);
            Console.WriteLine($"  Ciphertext: {ciphertext.Length} bytes (includes nonce + tag)");

            // Decrypt
            var decrypted = await encryption.DecryptAsync(ciphertext, keyId);
            Console.WriteLine($"  Decrypted:  {Encoding.UTF8.GetString(decrypted)}");
            Console.WriteLine($"  Round-trip match: {plaintext.AsSpan().SequenceEqual(decrypted)}\n");

            // ── 3. Key rotation ───────────────────────────────────────────────
            Console.WriteLine("--- Key Rotation ---");
            await encryption.RotateKeyAsync(keyId);
            var newVersion = await keyStore.GetCurrentVersionAsync(keyId);
            Console.WriteLine($"  Rotated key '{keyId}': version={newVersion}");

            // Encrypt with new version, decrypt still works
            var ciphertext2 = await encryption.EncryptAsync(plaintext, keyId);
            var decrypted2 = await encryption.DecryptAsync(ciphertext2, keyId);
            Console.WriteLine($"  Post-rotation round-trip: {plaintext.AsSpan().SequenceEqual(decrypted2)}\n");

            // ── 4. Topic encryption config ────────────────────────────────────
            Console.WriteLine("--- Topic Encryption Config ---");
            var topicEncryption = new TopicEncryptionConfig
            {
                Enabled = true,
                KeyId = keyId,
                Algorithm = "AES-256-GCM"
            };
            Console.WriteLine($"  Topic encryption: Enabled={topicEncryption.Enabled}, " +
                              $"KeyId={topicEncryption.KeyId}, Algo={topicEncryption.Algorithm}\n");

            // ── 5. OIDC configuration (demo — no live IdP) ───────────────────
            Console.WriteLine("--- OIDC Configuration ---");
            var oidcConfig = new OidcConfig
            {
                Authority = "https://login.example.com",
                ClientId = "beep-streaming",
                Audience = "beep-api",
                ValidateIssuer = true,
                ValidateAudience = true,
                ClockSkew = TimeSpan.FromMinutes(5),
                KeyRefreshInterval = TimeSpan.FromHours(24)
            };
            Console.WriteLine($"  Authority:  {oidcConfig.Authority}");
            Console.WriteLine($"  ClientId:   {oidcConfig.ClientId}");
            Console.WriteLine($"  Audience:   {oidcConfig.Audience}");
            Console.WriteLine($"  ClockSkew:  {oidcConfig.ClockSkew}\n");

            // ── 6. StreamIdentity (simulated post-auth) ──────────────────────
            Console.WriteLine("--- Stream Identity ---");
            var identity = new StreamIdentity
            {
                Subject = "user-42",
                Issuer = "https://login.example.com",
                Roles = new[] { "admin", "publisher" },
                Scopes = new[] { "stream:read", "stream:write" },
                TenantId = "tenant-acme"
            };
            Console.WriteLine($"  Subject:   {identity.Subject}");
            Console.WriteLine($"  Issuer:    {identity.Issuer}");
            Console.WriteLine($"  HasRole('admin'):         {identity.HasRole("admin")}");
            Console.WriteLine($"  HasScope('stream:write'): {identity.HasScope("stream:write")}");
            Console.WriteLine($"  TenantId:  {identity.TenantId}\n");

            // ── 7. Auth middleware (interceptor) ──────────────────────────────
            Console.WriteLine("--- StreamAuthMiddleware ---");
            Console.WriteLine("  StreamAuthMiddleware implements IProducerInterceptor + IConsumerInterceptor");
            Console.WriteLine("  Order = -100 (runs first in interceptor chain)");
            Console.WriteLine("  Validates bearer tokens from envelope headers before publish/consume.\n");

            // Clean up demo key directory
            try { Directory.Delete(keyDir, recursive: true); } catch { /* best-effort */ }

            Console.WriteLine("=== Encryption & Security Example Complete ===");
        }
    }
}
