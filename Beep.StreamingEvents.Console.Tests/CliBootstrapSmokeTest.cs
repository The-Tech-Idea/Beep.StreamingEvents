using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Console.Tests;

[Trait("Category", "CliSmoke")]
public sealed class CliBootstrapSmokeTest
{
    public CliBootstrapSmokeTest()
    {
        PlatformHost.Build([]);
    }

    public static IEnumerable<object[]> HelpCommands()
    {
        yield return [new[] { "--help" }];
        yield return [new[] { "node", "--help" }];
        yield return [new[] { "node", "config", "--help" }];
        yield return [new[] { "storage", "--help" }];
        yield return [new[] { "geo", "policy", "create", "--help" }];
    }

    [Fact]
    public void PlatformHost_Build_ResolvesCoreConsoleServices()
    {
        var services = PlatformHost.Services;

        Assert.NotNull(services.GetService<IBeepStreamNode>());
        Assert.NotNull(services.GetService<INodeRepository>());
        Assert.NotNull(services.GetService<INodeRegistry>());
        Assert.NotNull(services.GetService<IStreamingAdminService>());
        Assert.NotNull(services.GetService<INodeRuntimeProfileFacade>());
        Assert.NotNull(services.GetService<IStorageOperationsFacade>());
    }

    [Theory]
    [MemberData(nameof(HelpCommands))]
    public async Task CommandDispatch_HelpCommands_ReturnSuccess(string[] args)
    {
        var exitCode = await CommandDispatch.RunAsync(args);

        Assert.Equal(0, exitCode);
    }
}