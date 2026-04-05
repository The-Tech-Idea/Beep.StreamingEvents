using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="IPayloadStore"/> for the claim-check pattern.</summary>
    public sealed class SqlServerPayloadStore : IPayloadStore
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public SqlServerPayloadStore(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";

        public SqlServerPayloadStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<PayloadStoreEntry> StoreAsync(ReadOnlyMemory<byte> payload, string contentType, TimeSpan? ttl = null, CancellationToken ct = default)
        {
            var bytes = payload.ToArray();
            var entry = new PayloadStoreEntry { ContentType=contentType, SizeBytes=bytes.Length,
                Checksum=ComputeChecksum(bytes), ExpiresAt=ttl.HasValue ? DateTimeOffset.UtcNow.Add(ttl.Value) : null };
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT INTO payload_store(claim_id,content_type,size_bytes,checksum,stored_at,expires_at,metadata_json,payload_bytes)
                VALUES(@cid,@ctype,@size,@chk,@stored,@exp,@meta,@payload);";
            cmd.Parameters.AddWithValue("@cid", entry.ClaimId);
            cmd.Parameters.AddWithValue("@ctype", entry.ContentType ?? string.Empty);
            cmd.Parameters.AddWithValue("@size", entry.SizeBytes);
            cmd.Parameters.AddWithValue("@chk", entry.Checksum);
            cmd.Parameters.AddWithValue("@stored", entry.StoredAt.UtcDateTime.ToString("o"));
            cmd.Parameters.AddWithValue("@exp", entry.ExpiresAt.HasValue ? entry.ExpiresAt.Value.UtcDateTime.ToString("o") : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@meta", entry.Metadata is { Count: > 0 } ? JsonSerializer.Serialize(entry.Metadata) : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@payload", bytes);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            return entry;
        }

        public async Task<ReadOnlyMemory<byte>?> RetrieveAsync(string claimId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT payload_bytes FROM payload_store WHERE claim_id=@cid AND (expires_at IS NULL OR expires_at>@now);";
            cmd.Parameters.AddWithValue("@cid", claimId); cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("o"));
            var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            return result is byte[] b ? (ReadOnlyMemory<byte>)b : null;
        }

        public async Task<PayloadStoreEntry?> RetrieveMetadataAsync(string claimId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT claim_id,content_type,size_bytes,checksum,stored_at,expires_at FROM payload_store WHERE claim_id=@cid;";
            cmd.Parameters.AddWithValue("@cid", claimId);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (!await r.ReadAsync(ct).ConfigureAwait(false)) return null;
            return new PayloadStoreEntry { ClaimId=r.GetString(0), ContentType=r.GetString(1), SizeBytes=r.GetInt64(2),
                Checksum=r.GetString(3), StoredAt=DateTimeOffset.Parse(r.GetString(4)),
                ExpiresAt=r.IsDBNull(5)?null:DateTimeOffset.Parse(r.GetString(5)) };
        }

        public async Task DeleteAsync(string claimId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM payload_store WHERE claim_id=@cid;";
            cmd.Parameters.AddWithValue("@cid", claimId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async Task<bool> ExistsAsync(string claimId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM payload_store WHERE claim_id=@cid;";
            cmd.Parameters.AddWithValue("@cid", claimId);
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
        }

        public async IAsyncEnumerable<PayloadStoreEntry> ListExpiredAsync([EnumeratorCancellation] CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT claim_id,content_type,size_bytes,checksum,stored_at,expires_at FROM payload_store WHERE expires_at IS NOT NULL AND expires_at<=@now;";
            cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("o"));
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
                yield return new PayloadStoreEntry { ClaimId=r.GetString(0), ContentType=r.GetString(1), SizeBytes=r.GetInt64(2),
                    Checksum=r.GetString(3), StoredAt=DateTimeOffset.Parse(r.GetString(4)),
                    ExpiresAt=r.IsDBNull(5)?null:DateTimeOffset.Parse(r.GetString(5)) };
        }

        public async Task<int> PurgeExpiredAsync(CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM payload_store WHERE expires_at IS NOT NULL AND expires_at<=@now;";
            cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("o"));
            return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        private static string ComputeChecksum(byte[] data)
        {
            var hash = SHA256.HashData(data);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'payload_store',N'U') IS NULL
                CREATE TABLE payload_store (
                    claim_id NVARCHAR(200) PRIMARY KEY, content_type NVARCHAR(200) NOT NULL,
                    size_bytes BIGINT NOT NULL, checksum NVARCHAR(100) NOT NULL,
                    stored_at NVARCHAR(50) NOT NULL, expires_at NVARCHAR(50) NULL,
                    metadata_json NVARCHAR(MAX) NULL, payload_bytes VARBINARY(MAX) NOT NULL);
                IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_payload_expires')
                    CREATE INDEX IX_payload_expires ON payload_store(expires_at);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
