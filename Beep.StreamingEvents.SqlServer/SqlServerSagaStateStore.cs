using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>SQL Server-backed <see cref="ISagaStateStore{TState}"/> with optimistic concurrency.</summary>
    public sealed class SqlServerSagaStateStore<TState> : ISagaStateStore<TState>
    {
        private readonly string _connectionString;
        private volatile bool _initialized;

        public SqlServerSagaStateStore(BeepStreamConfigFile config)
            => _connectionString = config?.GetString("storage.sqlserver.connection.string",
                "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true")
                ?? "Server=localhost;Database=beep_stream;Integrated Security=true;TrustServerCertificate=true";

        public SqlServerSagaStateStore(string connectionString)
            => _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

        public async Task<SagaInstance<TState>?> LoadAsync(string sagaId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT saga_id,saga_name,status,state_json,current_step_index,
                completed_step_names_json,started_at,last_updated_at,completed_at,failure_reason,correlation_id,version
                FROM saga_state_store WHERE saga_id=@sid;";
            cmd.Parameters.AddWithValue("@sid", sagaId);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            return await r.ReadAsync(ct).ConfigureAwait(false) ? ReadInstance(r) : null;
        }

        public async Task SaveAsync(SagaInstance<TState> instance, long expectedVersion, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(instance);
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var tx = conn.BeginTransaction(System.Data.IsolationLevel.Serializable);
            try
            {
                long? currentVersion = null;
                await using (var qCmd = conn.CreateCommand())
                {
                    qCmd.Transaction = tx;
                    qCmd.CommandText = "SELECT version FROM saga_state_store WITH(UPDLOCK) WHERE saga_id=@sid;";
                    qCmd.Parameters.AddWithValue("@sid", instance.SagaId);
                    var result = await qCmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
                    if (result != null && result != DBNull.Value) currentVersion = (long)result;
                }

                long newVersion = (currentVersion ?? 0) + 1;
                if (currentVersion == null)
                {
                    if (expectedVersion != 0) throw new SagaConcurrencyException(instance.SagaId, expectedVersion, 0);
                    await using var ins = conn.CreateCommand(); ins.Transaction = tx;
                    ins.CommandText = @"INSERT INTO saga_state_store(saga_id,saga_name,status,state_json,current_step_index,
                        completed_step_names_json,started_at,last_updated_at,completed_at,failure_reason,correlation_id,version)
                        VALUES(@id,@name,@status,@state,@step,@steps,@started,@updated,@completed,@reason,@corr,@ver);";
                    SetSagaParams(ins, instance, newVersion);
                    await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                else
                {
                    if (expectedVersion != currentVersion.Value) throw new SagaConcurrencyException(instance.SagaId, expectedVersion, currentVersion.Value);
                    await using var upd = conn.CreateCommand(); upd.Transaction = tx;
                    upd.CommandText = @"UPDATE saga_state_store SET saga_name=@name,status=@status,state_json=@state,current_step_index=@step,
                        completed_step_names_json=@steps,last_updated_at=@updated,completed_at=@completed,failure_reason=@reason,
                        correlation_id=@corr,version=@ver WHERE saga_id=@id;";
                    SetSagaParams(upd, instance, newVersion);
                    await upd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                tx.Commit();
            }
            catch { tx.Rollback(); throw; }
        }

        public async Task DeleteAsync(string sagaId, CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM saga_state_store WHERE saga_id=@sid;";
            cmd.Parameters.AddWithValue("@sid", sagaId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        public async IAsyncEnumerable<SagaInstance<TState>> ListByStatusAsync(SagaStatus status, [EnumeratorCancellation] CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT saga_id,saga_name,status,state_json,current_step_index,
                completed_step_names_json,started_at,last_updated_at,completed_at,failure_reason,correlation_id,version
                FROM saga_state_store WHERE status=@status;";
            cmd.Parameters.AddWithValue("@status", status.ToString());
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false)) yield return ReadInstance(r);
        }

        public async IAsyncEnumerable<SagaInstance<TState>> ListTimedOutAsync(DateTimeOffset cutoff, [EnumeratorCancellation] CancellationToken ct = default)
        {
            await EnsureTableAsync(ct).ConfigureAwait(false);
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT saga_id,saga_name,status,state_json,current_step_index,
                completed_step_names_json,started_at,last_updated_at,completed_at,failure_reason,correlation_id,version
                FROM saga_state_store WHERE status='Running' AND last_updated_at<@cutoff;";
            cmd.Parameters.AddWithValue("@cutoff", cutoff.ToString("O"));
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false)) yield return ReadInstance(r);
        }

        private static void SetSagaParams(SqlCommand cmd, SagaInstance<TState> instance, long version)
        {
            cmd.Parameters.AddWithValue("@id", instance.SagaId);
            cmd.Parameters.AddWithValue("@name", (object?)instance.SagaName ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@status", instance.Status.ToString());
            cmd.Parameters.AddWithValue("@state", JsonSerializer.Serialize(instance.State));
            cmd.Parameters.AddWithValue("@step", instance.CurrentStepIndex);
            cmd.Parameters.AddWithValue("@steps", JsonSerializer.Serialize(instance.CompletedStepNames));
            cmd.Parameters.AddWithValue("@started", instance.StartedAt.ToString("O"));
            cmd.Parameters.AddWithValue("@updated", instance.LastUpdatedAt.ToString("O"));
            cmd.Parameters.AddWithValue("@completed", instance.CompletedAt.HasValue ? instance.CompletedAt.Value.ToString("O") : (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@reason", (object?)instance.FailureReason ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@corr", (object?)instance.CorrelationId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ver", version);
        }

        private static SagaInstance<TState> ReadInstance(SqlDataReader r) => new()
        {
            SagaId=r.GetString(0), SagaName=r.IsDBNull(1)?null:r.GetString(1),
            Status=Enum.Parse<SagaStatus>(r.GetString(2)),
            State=JsonSerializer.Deserialize<TState>(r.GetString(3))!,
            CurrentStepIndex=r.GetInt32(4),
            CompletedStepNames=JsonSerializer.Deserialize<List<string>>(r.GetString(5)) ?? new(),
            StartedAt=DateTimeOffset.Parse(r.GetString(6)),
            LastUpdatedAt=DateTimeOffset.Parse(r.GetString(7)),
            CompletedAt=r.IsDBNull(8)?null:DateTimeOffset.Parse(r.GetString(8)),
            FailureReason=r.IsDBNull(9)?null:r.GetString(9),
            CorrelationId=r.IsDBNull(10)?null:r.GetString(10),
            Version=r.GetInt64(11)
        };

        private SqlConnection OpenConnection() { var c = new SqlConnection(_connectionString); c.Open(); return c; }

        private async Task EnsureTableAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await using var conn = OpenConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"IF OBJECT_ID(N'saga_state_store',N'U') IS NULL
                CREATE TABLE saga_state_store (
                    saga_id NVARCHAR(200) PRIMARY KEY, saga_name NVARCHAR(500) NULL, status NVARCHAR(50) NOT NULL,
                    state_json NVARCHAR(MAX) NOT NULL, current_step_index INT NOT NULL,
                    completed_step_names_json NVARCHAR(MAX) NOT NULL, started_at NVARCHAR(50) NOT NULL,
                    last_updated_at NVARCHAR(50) NOT NULL, completed_at NVARCHAR(50) NULL,
                    failure_reason NVARCHAR(MAX) NULL, correlation_id NVARCHAR(200) NULL, version BIGINT NOT NULL);
                IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_saga_status')
                    CREATE INDEX IX_saga_status ON saga_state_store(status);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }
    }
}
