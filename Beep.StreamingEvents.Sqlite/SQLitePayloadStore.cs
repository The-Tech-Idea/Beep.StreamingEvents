using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="IPayloadStore"/> for the claim-check pattern.
    /// Stores large payloads as BLOBs with SHA-256 checksums and optional TTL.
    /// </summary>
    public sealed class SQLitePayloadStore : IPayloadStore
    {
        private readonly string _connectionString;
        private bool _initialized;

        public SQLitePayloadStore(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLitePayloadStore(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── IPayloadStore ─────────────────────────────────────────────────────

        public async Task<PayloadStoreEntry> StoreAsync(
            ReadOnlyMemory<byte> payload,
            string contentType,
            TimeSpan? ttl = null,
            CancellationToken ct = default)
        {
            var bytes = payload.ToArray();
            var checksum = ComputeChecksum(bytes);
            var entry = new PayloadStoreEntry
            {
                ContentType = contentType,
                SizeBytes = bytes.Length,
                Checksum = checksum,
                ExpiresAt = ttl.HasValue ? DateTimeOffset.UtcNow.Add(ttl.Value) : null
            };

            await EnsureTableAsync(ct).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO payload_store
                    (claim_id, content_type, size_bytes, checksum, stored_at, expires_at, metadata_json, payload_bytes)
                VALUES
                    (@cid, @ctype, @size, @chk, @stored, @exp, @meta, @payload);";
            cmd.Parameters.AddWithValue("@cid", entry.ClaimId);
            cmd.Parameters.AddWithValue("@ctype", entry.ContentType ?? string.Empty);
            cmd.Parameters.AddWithValue("@size", entry.SizeBytes);
            cmd.Parameters.AddWithValue("@chk", entry.Checksum);
            cmd.Parameters.AddWithValue("@stored", entry.StoredAt.UtcDateTime.ToString("o"));
            cmd.Parameters.AddWithValue("@exp", entry.ExpiresAt.HasValue
                ? (object)entry.ExpiresAt.Value.UtcDateTime.ToString("o")
                : DBNull.Value);

            var metaJson = entry.Metadata is { Count: > 0 }
                ? JsonSerializer.Serialize(entry.Metadata)
                : null;
            cmd.Parameters.AddWithValue("@meta", (object?)metaJson ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@payload", bytes);

            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            return entry;
        }

        public async Task<ReadOnlyMemory<byte>?> RetrieveAsync(string claimId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT payload_bytes, expires_at FROM payload_store WHERE claim_id = @cid;";
            cmd.Parameters.AddWithValue("@cid", claimId);

            using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (!await reader.ReadAsync(ct).ConfigureAwait(false)) return null;

            if (!reader.IsDBNull(1))
            {
                var expStr = reader.GetString(1);
                if (DateTimeOffset.Parse(expStr) <= DateTimeOffset.UtcNow)
                    return null;
            }

            return (byte[])reader[0];
        }

        public async Task<PayloadStoreEntry?> RetrieveMetadataAsync(string claimId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT claim_id, content_type, size_bytes, checksum, stored_at, expires_at, metadata_json
                FROM payload_store WHERE claim_id = @cid;";
            cmd.Parameters.AddWithValue("@cid", claimId);

            using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (!await reader.ReadAsync(ct).ConfigureAwait(false)) return null;

            var entry = ReadMetadata(reader);
            if (entry.ExpiresAt.HasValue && entry.ExpiresAt.Value <= DateTimeOffset.UtcNow)
                return null;

            return entry;
        }

        public async Task DeleteAsync(string claimId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM payload_store WHERE claim_id = @cid;";
            cmd.Parameters.AddWithValue("@cid", claimId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<bool> ExistsAsync(string claimId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT expires_at FROM payload_store WHERE claim_id = @cid;";
            cmd.Parameters.AddWithValue("@cid", claimId);

            using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (!await reader.ReadAsync(ct).ConfigureAwait(false)) return false;

            if (!reader.IsDBNull(0))
            {
                var expStr = reader.GetString(0);
                if (DateTimeOffset.Parse(expStr) <= DateTimeOffset.UtcNow)
                    return false;
            }

            return true;
        }

        public async IAsyncEnumerable<PayloadStoreEntry> ListExpiredAsync(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            var nowStr = DateTimeOffset.UtcNow.UtcDateTime.ToString("o");
            cmd.CommandText = @"
                SELECT claim_id, content_type, size_bytes, checksum, stored_at, expires_at, metadata_json
                FROM payload_store
                WHERE expires_at IS NOT NULL AND expires_at <= @now;";
            cmd.Parameters.AddWithValue("@now", nowStr);

            using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                yield return ReadMetadata(reader);
            }
        }

        public async Task<int> PurgeExpiredAsync(CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            var nowStr = DateTimeOffset.UtcNow.UtcDateTime.ToString("o");
            cmd.CommandText = "DELETE FROM payload_store WHERE expires_at IS NOT NULL AND expires_at <= @now;";
            cmd.Parameters.AddWithValue("@now", nowStr);
            return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private SqliteConnection OpenConnection()
        {
            var conn = new SqliteConnection(_connectionString);
            conn.Open();
            return conn;
        }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS payload_store (
                    claim_id      TEXT NOT NULL PRIMARY KEY,
                    content_type  TEXT NOT NULL,
                    size_bytes    INTEGER NOT NULL,
                    checksum      TEXT NOT NULL,
                    stored_at     TEXT NOT NULL,
                    expires_at    TEXT,
                    metadata_json TEXT,
                    payload_bytes BLOB NOT NULL
                );
                CREATE INDEX IF NOT EXISTS idx_payload_store_expires ON payload_store (expires_at) WHERE expires_at IS NOT NULL;";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }

        private static PayloadStoreEntry ReadMetadata(SqliteDataReader r)
        {
            Dictionary<string, string>? meta = null;
            if (!r.IsDBNull(6))
            {
                var json = r.GetString(6);
                meta = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            }

            DateTimeOffset? expiresAt = null;
            if (!r.IsDBNull(5))
                expiresAt = DateTimeOffset.Parse(r.GetString(5));

            return new PayloadStoreEntry
            {
                ClaimId = r.GetString(0),
                ContentType = r.GetString(1),
                SizeBytes = r.GetInt64(2),
                Checksum = r.GetString(3),
                StoredAt = DateTimeOffset.Parse(r.GetString(4)),
                ExpiresAt = expiresAt,
                Metadata = meta ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            };
        }

        private static string ComputeChecksum(byte[] data)
        {
            var hash = SHA256.HashData(data);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
    }
}
