using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class AlertReliabilityRegressionTest
{
    [Fact]
    public async Task RaiseAsync_ChannelFailure_IsLogged_AndOtherChannelsStillRun()
    {
        var logger = new TestLogger<AlertManager>();
        var manager = new AlertManager(new FixedMetricsCollector(), logger);
        var delivered = new List<AlertHistoryEntry>();

        manager.AddChannel(new ThrowingChannel("failing-channel"));
        manager.AddChannel(new CapturingChannel("capturing-channel", delivered));

        await manager.RaiseAsync("manual", "Warning", "manual-alert");

        var alert = Assert.Single(delivered);
        Assert.Equal("external-manual", alert.RuleId);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning
            && entry.Message.Contains("failing-channel", StringComparison.OrdinalIgnoreCase)
            && entry.Message.Contains("external-manual", StringComparison.OrdinalIgnoreCase));

        await manager.DisposeAsync();
    }

    [Fact]
    public async Task Start_TransientEvaluationFailure_IsLogged_AndLoopRecovers()
    {
        var logger = new TestLogger<AlertManager>();
        var collector = new FlakyMetricsCollector();
        var delivered = new List<AlertHistoryEntry>();
        var manager = new AlertManager(collector, logger);

        manager.AddChannel(new CapturingChannel("capturing-channel", delivered));
        await manager.AddRuleAsync(new AlertRuleDto
        {
            RuleId = "rule-1",
            Name = "messages-in-high",
            Metric = "messages.in",
            Operator = "gt",
            Threshold = 10,
            Severity = "Critical"
        });

        manager.Start(TimeSpan.FromMilliseconds(20));

        await WaitForConditionAsync(
            () => Task.FromResult(logger.Entries.Any(entry =>
                entry.Level == LogLevel.Warning
                && entry.Message.Contains("Alert evaluation loop failed", StringComparison.OrdinalIgnoreCase))),
            TimeSpan.FromSeconds(5),
            "alert manager to log a transient evaluation failure");

        await WaitForConditionAsync(
            () => Task.FromResult(delivered.Count > 0),
            TimeSpan.FromSeconds(5),
            "alert manager to recover and deliver a fired alert");

        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning
            && entry.Message.Contains("Alert evaluation loop failed", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(delivered, entry => entry.RuleId == "rule-1");

        await manager.DisposeAsync();
    }

    private static async Task WaitForConditionAsync(Func<Task<bool>> condition, TimeSpan timeout, string description)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            if (await condition().ConfigureAwait(false))
                return;

            await Task.Delay(25).ConfigureAwait(false);
        }

        throw new TimeoutException($"Timed out waiting for {description}.");
    }
}

sealed class FixedMetricsCollector : IMetricsCollector
{
    public Task<MetricsSnapshot> CollectAsync(CancellationToken ct = default) =>
        Task.FromResult(new MetricsSnapshot(
            NodeId: "node-1",
            CollectedAt: DateTime.UtcNow,
            TotalMessagesIn: 42,
            TotalMessagesOut: 10,
            PendingMessages: 0,
            StoredBytes: 0,
            TopicCount: 1,
            ActiveConsumerGroups: 1,
            TotalNodes: 1,
            HealthyNodes: 1,
            FaultedNodes: 0,
            OutboxPending: 0,
            DlqTotal: 0,
            Uptime: TimeSpan.FromMinutes(5)));
}

sealed class FlakyMetricsCollector : IMetricsCollector
{
    private int _attempts;

    public Task<MetricsSnapshot> CollectAsync(CancellationToken ct = default)
    {
        if (Interlocked.Increment(ref _attempts) == 1)
            throw new InvalidOperationException("Injected metrics failure");

        return Task.FromResult(new MetricsSnapshot(
            NodeId: "node-1",
            CollectedAt: DateTime.UtcNow,
            TotalMessagesIn: 42,
            TotalMessagesOut: 10,
            PendingMessages: 0,
            StoredBytes: 0,
            TopicCount: 1,
            ActiveConsumerGroups: 1,
            TotalNodes: 1,
            HealthyNodes: 1,
            FaultedNodes: 0,
            OutboxPending: 0,
            DlqTotal: 0,
            Uptime: TimeSpan.FromMinutes(5)));
    }
}

sealed class ThrowingChannel : IAlertNotificationChannel
{
    public ThrowingChannel(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public Task NotifyAsync(AlertHistoryEntry alert, CancellationToken ct = default)
        => throw new InvalidOperationException("Injected channel failure");
}

sealed class CapturingChannel : IAlertNotificationChannel
{
    private readonly List<AlertHistoryEntry> _delivered;

    public CapturingChannel(string name, List<AlertHistoryEntry> delivered)
    {
        Name = name;
        _delivered = delivered;
    }

    public string Name { get; }

    public Task NotifyAsync(AlertHistoryEntry alert, CancellationToken ct = default)
    {
        _delivered.Add(alert);
        return Task.CompletedTask;
    }
}

sealed class TestLogger<T> : ILogger<T>
{
    public List<TestLogEntry> Entries { get; } = new();

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        Entries.Add(new TestLogEntry(logLevel, formatter(state, exception), exception));
    }

    public sealed record TestLogEntry(LogLevel Level, string Message, Exception? Exception);

    private sealed class NullScope : IDisposable
    {
        public static NullScope Instance { get; } = new();
        public void Dispose() { }
    }
}