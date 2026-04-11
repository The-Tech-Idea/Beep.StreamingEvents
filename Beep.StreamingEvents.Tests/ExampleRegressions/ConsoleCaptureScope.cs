using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[CollectionDefinition("ConsoleExample", DisableParallelization = true)]
public sealed class ConsoleExampleCollection
{
}

internal sealed class ConsoleCaptureScope : IAsyncDisposable
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly TextWriter _originalOut;
    private readonly StringWriter _capture;
    private bool _disposed;

    private ConsoleCaptureScope(TextWriter originalOut, StringWriter capture)
    {
        _originalOut = originalOut;
        _capture = capture;
    }

    public string Output => _capture.ToString();

    public static async Task<ConsoleCaptureScope> CreateAsync()
    {
        await Gate.WaitAsync().ConfigureAwait(false);

        var capture = new StringWriter();
        var scope = new ConsoleCaptureScope(Console.Out, capture);
        Console.SetOut(capture);
        return scope;
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return default;
        }

        _disposed = true;
        Console.SetOut(_originalOut);
        _capture.Dispose();
        Gate.Release();
        return default;
    }
}