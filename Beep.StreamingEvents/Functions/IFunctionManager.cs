using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Functions;

/// <summary>
/// Abstracts stream processing function lifecycle so consumers depend on the contract
/// rather than the concrete <see cref="FunctionManager"/>.
/// </summary>
public interface IFunctionManager : IAsyncDisposable
{
    Task<FunctionDeployResult> DeployAsync(FunctionConfig config, CancellationToken ct = default);
    Task<bool> StartAsync(string functionName, CancellationToken ct = default);
    Task<bool> StopAsync(string functionName, CancellationToken ct = default);
    Task<bool> PauseAsync(string functionName, CancellationToken ct = default);
    Task<bool> ResumeAsync(string functionName, CancellationToken ct = default);
    Task<bool> DeleteAsync(string functionName, CancellationToken ct = default);
    FunctionStatusInfo? GetStatus(string functionName);
    IReadOnlyList<FunctionStatusInfo> ListAll();
}
