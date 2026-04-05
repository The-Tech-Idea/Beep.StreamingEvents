using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// SQLite-backed <see cref="ISagaStateStore{TState}"/> with optimistic concurrency.
    /// Saga state is serialised to JSON and stored alongside version/status metadata.
    /// </summary>
    public sealed class SQLiteSagaStateStore<TState> : ISagaStateStore<TState>
    {
        private readonly string _connectionString;
        private bool _initialized;

        public SQLiteSagaStateStore(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.sqlite.connection.string", "Data Source=beep_stream.db")
                                ?? "Data Source=beep_stream.db";
        }

        public SQLiteSagaStateStore(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── ISagaStateStore ───────────────────────────────────────────────────

        public async Task<SagaInstance<TState>?> LoadAsync(string sagaId, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT saga_id, saga_name, status, state_json, current_step_index,
                       completed_step_names_json, started_at, last_updated_at, completed_at,
                       failure_reason, correlation_id, version
                FROM saga_state_store
                WHERE saga_id = @sid;";
            cmd.Parameters.AddWithValue("@sid", sagaId);

            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return null;

            return ReadInstance(reader);
        }

        public async Task SaveAsync(SagaInstance<TState> instance, long expectedVersion, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(instance);
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();
            try
            {
                // Check current version
                long? currentVersion = null;
                using (var qCmd = conn.CreateCommand())
                {
                    qCmd.Transaction = tx;
                    qCmd.CommandText = "SELECT version FROM saga_state_store WHERE saga_id = @sid;";
                    qCmd.Parameters.AddWithValue("@sid", instance.SagaId);
                    var result = await qCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                    if (result != null && result != DBNull.Value)
                        currentVersion = (long)result;
                }

                if (currentVersion == null)
                {
                    // Insert new saga
                    if (expectedVersion != 0)
                        throw new SagaConcurrencyException(instance.SagaId, expectedVersion, 0);

                    using var iCmd = conn.CreateCommand();
                    iCmd.Transaction = tx;
                    iCmd.CommandText = @"
                        INSERT INTO saga_state_store
                            (saga_id, saga_name, status, state_json, current_step_index,
                             completed_step_names_json, started_at, last_updated_at, completed_at,
                             failure_reason, correlation_id, version)
                        VALUES
                            (@sid, @name, @status, @state, @step, @steps, @start, @upd, @comp, @fail, @corr, @ver);";
                    BindParams(iCmd, instance);
                    await iCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    // Update existing saga with version check
                    if (currentVersion.Value != expectedVersion)
                        throw new SagaConcurrencyException(instance.SagaId, expectedVersion, currentVersion.Value);

                    using var uCmd = conn.CreateCommand();
                    uCmd.Transaction = tx;
                    uCmd.CommandText = @"
                        UPDATE saga_state_store SET
                            saga_name = @name,
                            status = @status,
                            state_json = @state,
                            current_step_index = @step,
                            completed_step_names_json = @steps,
                            started_at = @start,
                            last_updated_at = @upd,
                            completed_at = @comp,
                            failure_reason = @fail,
                            correlation_id = @corr,
                            version = @ver
                        WHERE saga_id = @sid;";
                    BindParams(uCmd, instance);
                    await uCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        public async Task DeleteAsync(string sagaId, CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM saga_state_store WHERE saga_id = @sid;";
            cmd.Parameters.AddWithValue("@sid", sagaId);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async IAsyncEnumerable<SagaInstance<TState>> ListByStatusAsync(
            SagaStatus status,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT saga_id, saga_name, status, state_json, current_step_index,
                       completed_step_names_json, started_at, last_updated_at, completed_at,
                       failure_reason, correlation_id, version
                FROM saga_state_store
                WHERE status = @st;";
            cmd.Parameters.AddWithValue("@st", (int)status);

            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return ReadInstance(reader);
            }
        }

        public async IAsyncEnumerable<SagaInstance<TState>> ListTimedOutAsync(
            DateTimeOffset before,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await EnsureTableAsync(cancellationToken).ConfigureAwait(false);

            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT saga_id, saga_name, status, state_json, current_step_index,
                       completed_step_names_json, started_at, last_updated_at, completed_at,
                       failure_reason, correlation_id, version
                FROM saga_state_store
                WHERE status = @running AND last_updated_at < @before;";
            cmd.Parameters.AddWithValue("@running", (int)SagaStatus.Running);
            cmd.Parameters.AddWithValue("@before", before.UtcDateTime.ToString("o"));

            using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return ReadInstance(reader);
            }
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
                CREATE TABLE IF NOT EXISTS saga_state_store (
                    saga_id                     TEXT    NOT NULL PRIMARY KEY,
                    saga_name                   TEXT    NOT NULL,
                    status                      INTEGER NOT NULL,
                    state_json                  TEXT    NOT NULL,
                    current_step_index          INTEGER NOT NULL,
                    completed_step_names_json   TEXT,
                    started_at                  TEXT    NOT NULL,
                    last_updated_at             TEXT    NOT NULL,
                    completed_at                TEXT,
                    failure_reason              TEXT,
                    correlation_id              TEXT    NOT NULL DEFAULT '',
                    version                     INTEGER NOT NULL DEFAULT 0
                );
                CREATE INDEX IF NOT EXISTS idx_saga_status ON saga_state_store (status);
                CREATE INDEX IF NOT EXISTS idx_saga_timeout ON saga_state_store (status, last_updated_at);";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            _initialized = true;
        }

        private static void BindParams(SqliteCommand cmd, SagaInstance<TState> inst)
        {
            cmd.Parameters.AddWithValue("@sid", inst.SagaId);
            cmd.Parameters.AddWithValue("@name", inst.SagaName ?? string.Empty);
            cmd.Parameters.AddWithValue("@status", (int)inst.Status);
            cmd.Parameters.AddWithValue("@state", JsonSerializer.Serialize(inst.State));
            cmd.Parameters.AddWithValue("@step", inst.CurrentStepIndex);

            var stepsJson = inst.CompletedStepNames is { Count: > 0 }
                ? JsonSerializer.Serialize(inst.CompletedStepNames)
                : null;
            cmd.Parameters.AddWithValue("@steps", (object?)stepsJson ?? DBNull.Value);

            cmd.Parameters.AddWithValue("@start", inst.StartedAt.UtcDateTime.ToString("o"));
            cmd.Parameters.AddWithValue("@upd", inst.LastUpdatedAt.UtcDateTime.ToString("o"));
            cmd.Parameters.AddWithValue("@comp", inst.CompletedAt.HasValue
                ? (object)inst.CompletedAt.Value.UtcDateTime.ToString("o")
                : DBNull.Value);
            cmd.Parameters.AddWithValue("@fail", (object?)inst.FailureReason ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@corr", inst.CorrelationId ?? string.Empty);
            cmd.Parameters.AddWithValue("@ver", inst.Version);
        }

        private static SagaInstance<TState> ReadInstance(SqliteDataReader r)
        {
            List<string>? stepNames = null;
            if (!r.IsDBNull(5))
            {
                var json = r.GetString(5);
                stepNames = JsonSerializer.Deserialize<List<string>>(json);
            }

            return new SagaInstance<TState>
            {
                SagaId = r.GetString(0),
                SagaName = r.GetString(1),
                Status = (SagaStatus)r.GetInt32(2),
                State = JsonSerializer.Deserialize<TState>(r.GetString(3))!,
                CurrentStepIndex = r.GetInt32(4),
                CompletedStepNames = stepNames?.AsReadOnly() ?? (IReadOnlyList<string>)Array.Empty<string>(),
                StartedAt = DateTimeOffset.Parse(r.GetString(6)),
                LastUpdatedAt = DateTimeOffset.Parse(r.GetString(7)),
                CompletedAt = r.IsDBNull(8) ? null : DateTimeOffset.Parse(r.GetString(8)),
                FailureReason = r.IsDBNull(9) ? null : r.GetString(9),
                CorrelationId = r.GetString(10),
                Version = r.GetInt64(11)
            };
        }
    }
}
