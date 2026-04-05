using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    public partial class EventStreamingCoordinator
    {
        // Optional transactional producer — null when EOS is not configured.
        private ITransactionalProducer<object> _transactionalProducer;

        // Tracks active transactions keyed by transactionId for idempotency guard.
        private readonly ConcurrentDictionary<string, IStreamTransaction> _inflightTransactions
            = new(StringComparer.Ordinal);

        // ── Initialisation ────────────────────────────────────────────────────

        /// <summary>
        /// Registers a transactional producer and initialises exactly-once semantics with the broker.
        /// Must be called before <see cref="ExecuteInTransactionAsync{TPayload}"/>.
        /// </summary>
        /// <param name="producer">The EOS-capable producer.</param>
        /// <param name="options">Transactional options including the stable TransactionalId.</param>
        public async Task InitTransactionsAsync(
            ITransactionalProducer<object> producer,
            TransactionOptions             options,
            CancellationToken              cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(producer);
            ArgumentNullException.ThrowIfNull(options);

            _transactionalProducer = producer;
            await producer.InitTransactionsAsync(options, cancellationToken).ConfigureAwait(false);
        }

        // ── Execute-in-transaction helpers ────────────────────────────────────

        private void ThrowIfTransactionsNotInitialised()
        {
            if (_transactionalProducer is null || !_transactionalProducer.IsTransactionReady)
                throw new InvalidOperationException(
                    "Transactional producer is not initialised. " +
                    "Call InitTransactionsAsync before executing transactional workflows.");
        }

        // ── Main EOS workflow ─────────────────────────────────────────────────

        /// <summary>
        /// Consume-transform-produce exactly-once pattern.
        /// <list type="bullet">
        ///   <item>Opens a transaction.</item>
        ///   <item>Calls <paramref name="transformAsync"/> which returns the (payload, output-topic) pair to publish.</item>
        ///   <item>Atomically sends the consumer offset inside the transaction.</item>
        ///   <item>Commits — or aborts on any exception.</item>
        /// </list>
        /// </summary>
        /// <typeparam name="TPayload">Type of the transformed payload to publish.</typeparam>
        /// <param name="consumedMessage">The incoming event whose offset will be committed atomically.</param>
        /// <param name="consumerGroupId">
        ///   The consumer group whose offset should be committed as part of the transaction.
        ///   Corresponds to the group that received <paramref name="consumedMessage"/>.
        /// </param>
        /// <param name="transformAsync">
        ///   Delegates the business transformation. Returns <c>(payload, outputTopic)</c>.
        ///   Returning <c>null</c> payload causes the input to be ACKed without any output being published.
        /// </param>
        /// <param name="cancellationToken">Allows the caller to cancel the operation.</param>
        public async Task ExecuteInTransactionAsync<TPayload>(
            ReceivedEvent<object>                                              consumedMessage,
            string                                                             consumerGroupId,
            Func<ReceivedEvent<object>, CancellationToken, Task<(TPayload? Payload, string OutputTopic)>> transformAsync,
            CancellationToken                                                  cancellationToken = default)
            where TPayload : class
        {
            ThrowIfTransactionsNotInitialised();

            var tx = CreateTransaction();
            _inflightTransactions[tx.TransactionId] = tx;

            try
            {
                await tx.BeginAsync(cancellationToken).ConfigureAwait(false);

                var (payload, outputTopic) = await transformAsync(consumedMessage, cancellationToken)
                    .ConfigureAwait(false);

                if (payload is not null)
                {
                    await _transactionalProducer
                        .PublishInTransactionAsync(tx, outputTopic, payload, cancellationToken: cancellationToken)
                        .ConfigureAwait(false);
                }

                // Commit the consumed offset atomically inside the transaction.
                // Kafka convention: commit offset+1 (next offset to fetch).
                var assignment = consumedMessage.Partition;
                var offsetCommit = new TransactionalOffsetCommit(
                    assignment?.Topic ?? consumedMessage.Envelope?.Topic ?? string.Empty,
                    assignment?.PartitionId ?? 0,
                    (assignment?.Offset ?? 0) + 1,
                    consumerGroupId ?? string.Empty);

                await _transactionalProducer
                    .SendConsumerOffsetsToTransactionAsync(
                        tx,
                        new[] { offsetCommit },
                        cancellationToken)
                    .ConfigureAwait(false);

                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await SafeAbortAsync(tx, CancellationToken.None).ConfigureAwait(false);
                throw;
            }
            finally
            {
                _inflightTransactions.TryRemove(tx.TransactionId, out _);
                await tx.DisposeAsync().ConfigureAwait(false);
            }
        }

        // ── State inspection ──────────────────────────────────────────────────

        /// <summary>Returns the state of the most recently created transaction, or <see cref="TransactionState.Inactive"/>.</summary>
        public TransactionState GetTransactionState()
        {
            if (_transactionalProducer is null) return TransactionState.Inactive;

            // Surface the state from the first in-flight transaction if any exist.
            foreach (var tx in _inflightTransactions.Values)
                return tx.State;

            return TransactionState.Inactive;
        }

        /// <summary>Aborts all in-flight transactions (e.g. on shutdown or fatal error).</summary>
        public async Task AbortCurrentTransactionAsync(CancellationToken cancellationToken = default)
        {
            foreach (var tx in _inflightTransactions.Values)
                await SafeAbortAsync(tx, cancellationToken).ConfigureAwait(false);

            _inflightTransactions.Clear();
        }

        // ── Private helpers ───────────────────────────────────────────────────

        /// <summary>Factory for obtaining a new <see cref="IStreamTransaction"/>.</summary>
        private static IStreamTransaction CreateTransaction()
            => new InProcessStreamTransaction();

        private static async Task SafeAbortAsync(IStreamTransaction tx, CancellationToken ct)
        {
            try { await tx.AbortAsync(ct).ConfigureAwait(false); }
            catch { /* swallow — we already have the primary exception */ }
        }

        // ── In-process transaction ─────────────────────────────────────────────

        /// <summary>
        /// Minimal in-process <see cref="IStreamTransaction"/> used when the underlying
        /// broker adapter enforces transactional semantics independently.
        /// Real Kafka adapters would implement this against librdkafka's transactional API.
        /// </summary>
        private sealed class InProcessStreamTransaction : IStreamTransaction
        {
            public string           TransactionId { get; } = Guid.NewGuid().ToString("N");
            public TransactionState State         { get; private set; } = TransactionState.Inactive;

            public Task BeginAsync(CancellationToken ct = default)
            {
                State = TransactionState.Active;
                return Task.CompletedTask;
            }

            public Task CommitAsync(CancellationToken ct = default)
            {
                State = TransactionState.Committed;
                return Task.CompletedTask;
            }

            public Task AbortAsync(CancellationToken ct = default)
            {
                State = TransactionState.Aborted;
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync()
            {
                if (State == TransactionState.Active)
                    State = TransactionState.Aborted;   // Safety net — caller should have aborted explicitly
                return ValueTask.CompletedTask;
            }
        }
    }
}
