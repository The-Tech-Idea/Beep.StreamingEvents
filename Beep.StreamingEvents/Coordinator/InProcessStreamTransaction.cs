using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Minimal in-process <see cref="IStreamTransaction"/> implementation.
    /// Used when the underlying broker adapter enforces transactional semantics independently
    /// (e.g. <c>InMemoryBrokerAdapter</c>). Real Kafka adapters implement this against
    /// librdkafka's transactional API.
    /// <para>
    /// This class has zero dependencies on <see cref="EventStreamingCoordinator"/> fields.
    /// It is created via <c>EventStreamingCoordinator.CreateTransaction()</c> which acts
    /// as a factory. The separation makes the implementation independently testable.
    /// </para>
    /// </summary>
    internal sealed class InProcessStreamTransaction : IStreamTransaction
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
                State = TransactionState.Aborted;
            return ValueTask.CompletedTask;
        }
    }
}
