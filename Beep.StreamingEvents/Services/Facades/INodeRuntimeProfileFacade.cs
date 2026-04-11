using System;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>
/// Facade for loading, applying, and mutating the runtime configuration profile of a streaming node.
/// Supports reading the current profile, applying a named preset, setting individual config values,
/// and hot-switching the storage provider — all via <see cref="OperatorActionResult{T}"/> wrappers.
/// </summary>
public interface INodeRuntimeProfileFacade
{
    Task<OperatorActionResult<NodeRuntimeProfileSnapshot>> LoadAsync(
        string? configPath = null,
        CancellationToken ct = default);

    Task<OperatorActionResult<NodeRuntimeProfileSnapshot>> ApplyProfileAsync(
        ApplyNodeRuntimeProfileRequest request,
        CancellationToken ct = default);

    Task<OperatorActionResult<NodeRuntimeProfileSnapshot>> SetValueAsync(
        SetNodeRuntimeConfigValueRequest request,
        CancellationToken ct = default);

    Task<OperatorActionResult<NodeRuntimeProfileSnapshot>> SwitchStorageProviderAsync(
        SwitchNodeStorageProviderRequest request,
        IProgress<OperatorProgressUpdate>? progress = null,
        CancellationToken ct = default);
}