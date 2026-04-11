using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Functions;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FunctionManagerReliabilityRegressionTest
{
    [Fact]
    public async Task DisposeAsync_FunctionLifecycleFailures_AreLogged_AndOtherFunctionsStillDispose()
    {
        ThrowingLifecycleFunction.Reset();

        await using var storage = new InMemoryStorageProvider();
        await storage.InitializeAsync();
        var loggerFactory = new CapturingLoggerFactory();
        var windowLogger = new TestLogger<WindowManager>();
        await using var windowManager = new WindowManager(windowLogger, TimeSpan.FromMinutes(5));
        await using var manager = new FunctionManager(
            storage,
            new InMemoryFunctionStateStore(),
            windowManager,
            loggerFactory);

        var functionTypeName = typeof(ThrowingLifecycleFunction).AssemblyQualifiedName;
        Assert.NotNull(functionTypeName);

        var badResult = await manager.DeployAsync(new FunctionConfig
        {
            Name = "bad-function",
            InputTopic = "input-a",
            OutputTopic = "output-a",
            Type = FunctionType.Custom,
            ClassName = functionTypeName
        });

        var goodResult = await manager.DeployAsync(new FunctionConfig
        {
            Name = "good-function",
            InputTopic = "input-b",
            OutputTopic = "output-b",
            Type = FunctionType.Custom,
            ClassName = functionTypeName
        });

        Assert.True(badResult.Success);
        Assert.True(goodResult.Success);

        await manager.DisposeAsync();

        Assert.Contains(loggerFactory.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("Failed to stop function 'bad-function'", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(loggerFactory.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("Failed to dispose function 'bad-function'", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(ThrowingLifecycleFunction.DisposedFunctions, name =>
            string.Equals(name, "good-function", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class ThrowingLifecycleFunction : IBeepFunction
{
    private string _name = string.Empty;

    public static List<string> DisposedFunctions { get; } = new();

    public static void Reset()
    {
        DisposedFunctions.Clear();
    }

    public string Name => _name;
    public FunctionType Type => FunctionType.Custom;
    public FunctionStatus Status { get; private set; } = FunctionStatus.Deploying;

    public Task InitializeAsync(FunctionContext context, CancellationToken ct = default)
    {
        _name = context.Config.Name;
        Status = FunctionStatus.Stopped;
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        Status = FunctionStatus.Running;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        if (string.Equals(_name, "bad-function", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Injected stop failure");

        Status = FunctionStatus.Stopped;
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        if (string.Equals(_name, "bad-function", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Injected dispose failure");

        DisposedFunctions.Add(_name);
        return ValueTask.CompletedTask;
    }
}

sealed class CapturingLoggerFactory : ILoggerFactory
{
    public List<CapturedLogEntry> Entries { get; } = new();

    public void AddProvider(ILoggerProvider provider)
    {
    }

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, Entries);

    public void Dispose()
    {
    }

    public sealed record CapturedLogEntry(string Category, LogLevel Level, string Message, Exception? Exception);

    private sealed class CapturingLogger : ILogger
    {
        private readonly string _category;
        private readonly List<CapturedLogEntry> _entries;

        public CapturingLogger(string category, List<CapturedLogEntry> entries)
        {
            _category = category;
            _entries = entries;
        }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            _entries.Add(new CapturedLogEntry(_category, logLevel, formatter(state, exception), exception));
        }

        private sealed class NullScope : IDisposable
        {
            public static NullScope Instance { get; } = new();
            public void Dispose() { }
        }
    }
}