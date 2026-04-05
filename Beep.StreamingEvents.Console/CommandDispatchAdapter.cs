using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Script;

namespace TheTechIdea.Beep.StreamandEvents.Console;

/// <summary>
/// Bridges the console project's <see cref="CommandDispatch.RunAsync"/> to the
/// core lib's <see cref="IScriptDispatcher"/> interface so <see cref="ScriptRunner"/>
/// can dispatch commands without taking a direct dependency on the console assembly.
/// </summary>
internal sealed class CommandDispatchAdapter : IScriptDispatcher
{
    public Task<int> RunAsync(string[] args, CancellationToken ct = default)
        => CommandDispatch.RunAsync(args);
}
