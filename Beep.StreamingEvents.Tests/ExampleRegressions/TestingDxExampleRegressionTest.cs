using System;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Examples;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Collection("ConsoleExample")]
[Trait("Category", "ExampleRegression")]
public sealed class TestingDxExampleRegressionTest
{
    [Fact]
    public async Task RunAsync_CompletesWithCurrentTestingContracts()
    {
        await using var console = await ConsoleCaptureScope.CreateAsync();

        await TestingDxExample.RunAsync();

        var output = console.Output;
        Assert.Contains("=== Testing & DX Example ===", output, StringComparison.Ordinal);
        Assert.Contains("WaitForConditionAsync observed 5+ messages", output, StringComparison.Ordinal);
        Assert.Contains("Chaos Report:", output, StringComparison.Ordinal);
        Assert.Contains("BenchmarkSuite", output, StringComparison.Ordinal);
        Assert.Contains("=== Testing & DX Example Complete ===", output, StringComparison.Ordinal);
    }
}