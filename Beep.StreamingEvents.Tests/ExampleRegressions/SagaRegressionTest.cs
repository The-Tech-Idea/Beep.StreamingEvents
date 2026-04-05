using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Testing;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

// ─────────────────────────────────────────────────────────────────────────────
//  Local test state types
// ─────────────────────────────────────────────────────────────────────────────

file sealed class TestSagaState : ISagaState
{
    public string? OrderId { get; set; }
}

file sealed class PlaceOrderCommand
{
    public string OrderId { get; init; } = Guid.NewGuid().ToString();
}

// ─────────────────────────────────────────────────────────────────────────────
//  SagaRegressionTest
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Regression tests for <see cref="SagaOrchestrator{TState}"/> and
/// <see cref="InMemorySagaStateStore{TState}"/>.
/// </summary>
[Trait("Category", "ExampleRegression")]
public sealed class SagaRegressionTest : IAsyncLifetime
{
    private BeepTestKit _kit = null!;
    private InMemorySagaStateStore<TestSagaState> _store = null!;

    public async Task InitializeAsync()
    {
        _kit   = BeepTestKit.Create("saga-regression");
        _store = new InMemorySagaStateStore<TestSagaState>();
        await Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _kit.DisposeAsync();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private SagaOrchestrator<TestSagaState> BuildOrchestrator(
        IReadOnlyList<SagaStep<TestSagaState, object>>? steps = null)
    {
        var coordinator = ((BeepStreamingNode)_kit.Node).Coordinator;
        var serializer  = new JsonEventSerializer();
        return new SagaOrchestrator<TestSagaState>(
            steps ?? Array.Empty<SagaStep<TestSagaState, object>>(),
            _store,
            coordinator,
            serializer);
    }

    // ── Facts ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task StartAsync_NoSteps_StatusIsRunning()
    {
        // Arrange
        var orch = BuildOrchestrator();
        var sagaId        = Guid.NewGuid().ToString();
        var correlationId = Guid.NewGuid().ToString();

        // Act
        var instance = await orch.StartAsync<PlaceOrderCommand>(
            sagaId, correlationId, "orders.commands",
            new PlaceOrderCommand());

        // Assert — no steps means saga stays Running (nothing to wait for)
        Assert.NotNull(instance);
        Assert.True(instance.Status is SagaStatus.Running or SagaStatus.WaitingForReply,
            $"Expected Running or WaitingForReply, got {instance.Status}");
    }

    [Fact]
    public async Task StartAsync_DuplicateSagaId_ThrowsSagaAlreadyExistsException()
    {
        // Arrange
        var orch    = BuildOrchestrator();
        var sagaId  = Guid.NewGuid().ToString();
        var corrId1 = Guid.NewGuid().ToString();
        var corrId2 = Guid.NewGuid().ToString();

        await orch.StartAsync<PlaceOrderCommand>(
            sagaId, corrId1, "orders.commands", new PlaceOrderCommand());

        // Act + Assert
        await Assert.ThrowsAsync<SagaAlreadyExistsException>(async () =>
            await orch.StartAsync<PlaceOrderCommand>(
                sagaId, corrId2, "orders.commands", new PlaceOrderCommand()));
    }

    [Fact]
    public async Task StateStore_SaveAndLoad_RoundTrips()
    {
        // Arrange
        var id = Guid.NewGuid().ToString();
        var instance = new SagaInstance<TestSagaState>
        {
            SagaId        = id,
            SagaName      = "TestSaga",
            Status        = SagaStatus.Running,
            State         = new TestSagaState { OrderId = "order-42" },
            StartedAt     = DateTimeOffset.UtcNow,
            LastUpdatedAt = DateTimeOffset.UtcNow,
            Version       = 0
        };

        // Act
        await _store.SaveAsync(instance, expectedVersion: -1);
        var loaded = await _store.LoadAsync(id);

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal(id, loaded!.SagaId);
        Assert.Equal("order-42", loaded.State.OrderId);
        Assert.Equal(SagaStatus.Running, loaded.Status);
    }

    [Fact]
    public async Task StateStore_ListByStatusAsync_FiltersCorrectly()
    {
        // Arrange — two Running, one Completed
        for (var i = 0; i < 2; i++)
        {
            var id = Guid.NewGuid().ToString();
            await _store.SaveAsync(new SagaInstance<TestSagaState>
            {
                SagaId        = id,
                SagaName      = "Test",
                Status        = SagaStatus.Running,
                State         = new TestSagaState(),
                StartedAt     = DateTimeOffset.UtcNow,
                LastUpdatedAt = DateTimeOffset.UtcNow,
                Version       = 0
            }, expectedVersion: -1);
        }

        var completedId = Guid.NewGuid().ToString();
        await _store.SaveAsync(new SagaInstance<TestSagaState>
        {
            SagaId        = completedId,
            SagaName      = "Test",
            Status        = SagaStatus.Completed,
            State         = new TestSagaState(),
            StartedAt     = DateTimeOffset.UtcNow,
            LastUpdatedAt = DateTimeOffset.UtcNow,
            CompletedAt   = DateTimeOffset.UtcNow,
            Version       = 0
        }, expectedVersion: -1);

        // Act
        var running   = new List<SagaInstance<TestSagaState>>();
        var completed = new List<SagaInstance<TestSagaState>>();

        await foreach (var s in _store.ListByStatusAsync(SagaStatus.Running))
            running.Add(s);
        await foreach (var s in _store.ListByStatusAsync(SagaStatus.Completed))
            completed.Add(s);

        // Assert
        Assert.Equal(2, running.Count);
        Assert.Single(completed);
        Assert.Equal(completedId, completed[0].SagaId);
    }
}
