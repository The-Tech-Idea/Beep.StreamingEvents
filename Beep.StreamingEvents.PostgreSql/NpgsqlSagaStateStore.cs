using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>PostgreSQL-backed <see cref="ISagaStateStore{TState}"/>.</summary>
    public sealed class NpgsqlSagaStateStore<TState> : ISagaStateStore<TState>
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public NpgsqlSagaStateStore(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.postgres.connection.string",
                "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres")
                ?? "Host=localhost;Database=beep_stream;Username=postgres;Password=postgres";

        public NpgsqlSagaStateStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<SagaInstance<TState>?> LoadAsync(string sagaId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT saga_id,saga_type,status,version,state_json,correlation_id,
                created_at,updated_at,timeout_at,failure_reason FROM saga_states WHERE saga_id=@id;";
            cmd.Parameters.AddWithValue("@id", sagaId);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (!await r.ReadAsync(ct).ConfigureAwait(false)) return null;
            return ReadInstance(r);
        }

        public async Task SaveAsync(SagaInstance<TState> instance, long expectedVersion, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(instance);
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync(ct).ConfigureAwait(false);
            try
            {
                if (expectedVersion == 0)
                {
                    await using var ins = conn.CreateCommand(); ins.Transaction = tx;
                    ins.CommandText = @"INSERT INTO saga_states(saga_id,saga_type,status,version,state_json,
                        correlation_id,created_at,updated_at,timeout_at,failure_reason)
                        VALUES(@id,@type,@status,1,@state,@cid,@created,@updated,@timeout,@reason)
                        ON CONFLICT DO NOTHING;";
                    SetInsertParams(ins, instance);
                    if (await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 0)
                        throw new SagaConcurrencyException(instance.SagaId, expectedVersion, -1);
                }
                else
                {
                    await using var upd = conn.CreateCommand(); upd.Transaction = tx;
                    upd.CommandText = @"UPDATE saga_states SET status=@status,version=version+1,state_json=@state,
                        updated_at=@updated,timeout_at=@timeout,failure_reason=@reason
                        WHERE saga_id=@id AND version=@ver;";
                    upd.Parameters.AddWithValue("@id", instance.SagaId!);
                    upd.Parameters.AddWithValue("@status", instance.Status.ToString());
                    upd.Parameters.AddWithValue("@state", JsonSerializer.Serialize(instance.State));
                    upd.Parameters.AddWithValue("@updated", DateTimeOffset.UtcNow.ToString("O"));
                    upd.Parameters.AddWithValue("@timeout", instance.CompletedAt.HasValue ? instance.CompletedAt.Value.ToString("O") : (object)DBNull.Value);
                    upd.Parameters.AddWithValue("@reason", (object?)instance.FailureReason ?? DBNull.Value);
                    upd.Parameters.AddWithValue("@ver", expectedVersion);
                    if (await upd.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 0)
                        throw new SagaConcurrencyException(instance.SagaId, expectedVersion, -1);
                }
                await tx.CommitAsync(ct).ConfigureAwait(false);
            }
            catch { await tx.RollbackAsync(ct).ConfigureAwait(false); throw; }
        }

        public async Task DeleteAsync(string sagaId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM saga_states WHERE saga_id=@id;";
            cmd.Parameters.AddWithValue("@id", sagaId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async IAsyncEnumerable<SagaInstance<TState>> ListByStatusAsync(SagaStatus status, [EnumeratorCancellation] CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT saga_id,saga_type,status,version,state_json,correlation_id,
                created_at,updated_at,timeout_at,failure_reason FROM saga_states WHERE status=@status;";
            cmd.Parameters.AddWithValue("@status", status.ToString());
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false)) yield return ReadInstance(r);
        }

        public async IAsyncEnumerable<SagaInstance<TState>> ListTimedOutAsync(DateTimeOffset before, [EnumeratorCancellation] CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT saga_id,saga_type,status,version,state_json,correlation_id,
                created_at,updated_at,timeout_at,failure_reason FROM saga_states
                WHERE timeout_at IS NOT NULL AND timeout_at<=@before AND status NOT IN ('Completed','Failed','Compensated');";
            cmd.Parameters.AddWithValue("@before", before.ToString("O"));
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false)) yield return ReadInstance(r);
        }

        private static SagaInstance<TState> ReadInstance(NpgsqlDataReader r) => new()
        {
            SagaId=r.GetString(0), SagaName=r.IsDBNull(1)?null:r.GetString(1),
            Status=Enum.Parse<SagaStatus>(r.GetString(2)),
            Version=r.GetInt64(3), State=JsonSerializer.Deserialize<TState>(r.GetString(4))!,
            CorrelationId=r.IsDBNull(5)?null:r.GetString(5),
            StartedAt=DateTimeOffset.Parse(r.GetString(6)), LastUpdatedAt=DateTimeOffset.Parse(r.GetString(7)),
            CompletedAt=r.IsDBNull(8)?null:DateTimeOffset.Parse(r.GetString(8)),
            FailureReason=r.IsDBNull(9)?null:r.GetString(9)
        };

        private static void SetInsertParams(NpgsqlCommand cmd, SagaInstance<TState> i)
        {
            cmd.Parameters.AddWithValue("@id", i.SagaId!); cmd.Parameters.AddWithValue("@type", (object?)i.SagaName ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@status", i.Status.ToString()); cmd.Parameters.AddWithValue("@state", JsonSerializer.Serialize(i.State));
            cmd.Parameters.AddWithValue("@cid", (object?)i.CorrelationId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@created", i.StartedAt.ToString("O")); cmd.Parameters.AddWithValue("@updated", i.LastUpdatedAt.ToString("O"));
            cmd.Parameters.AddWithValue("@timeout", i.CompletedAt.HasValue?i.CompletedAt.Value.ToString("O"):(object)DBNull.Value);
            cmd.Parameters.AddWithValue("@reason", (object?)i.FailureReason ?? DBNull.Value);
        }

        private Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken ct)
        {
            var c = new NpgsqlConnection(_connectionString); return c.OpenAsync(ct).ContinueWith(_ => c, ct);
        }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = await OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"CREATE TABLE IF NOT EXISTS saga_states(
                saga_id TEXT PRIMARY KEY, saga_type TEXT, status TEXT NOT NULL, version BIGINT NOT NULL,
                state_json TEXT NOT NULL, correlation_id TEXT, created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL, timeout_at TEXT, failure_reason TEXT);
                CREATE INDEX IF NOT EXISTS IX_saga_status ON saga_states(status);
                CREATE INDEX IF NOT EXISTS IX_saga_timeout ON saga_states(timeout_at);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
