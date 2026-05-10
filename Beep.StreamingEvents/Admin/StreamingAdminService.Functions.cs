using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Functions;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

// ── Phase 5b – Stream Processing Functions ──────────────────────────────────

public sealed partial class StreamingAdminService
{
    public Task<OperationResult<IReadOnlyList<FunctionSummaryDto>>> ListFunctionsAsync(CancellationToken ct = default)
    {
        if (_functionManager is null)
            return Task.FromResult(OperationResult<IReadOnlyList<FunctionSummaryDto>>.Fail("Function manager not configured.", 501));

        var list = _functionManager.ListAll().Select(MapToSummary).ToList();
        return Task.FromResult(OperationResult<IReadOnlyList<FunctionSummaryDto>>.Ok(list));
    }

    public Task<OperationResult<FunctionDetailDto>> GetFunctionStatusAsync(string functionName, CancellationToken ct = default)
    {
        if (_functionManager is null)
            return Task.FromResult(OperationResult<FunctionDetailDto>.Fail("Function manager not configured.", 501));

        var info = _functionManager.GetStatus(functionName);
        if (info is null)
            return Task.FromResult(OperationResult<FunctionDetailDto>.NotFound($"Function '{functionName}' not found."));

        return Task.FromResult(OperationResult<FunctionDetailDto>.Ok(MapToDetail(info)));
    }

    // Returns the "not configured" error when _functionManager is null; null when available.
    private OperationResult<T>? FunctionManagerNotConfigured<T>() =>
        _functionManager is null
            ? OperationResult<T>.Fail("Function manager not configured.", 501)
            : null;

    public async Task<OperationResult<FunctionSummaryDto>> DeployFunctionAsync(DeployFunctionViewModel vm, CancellationToken ct = default)
    {
        if (FunctionManagerNotConfigured<FunctionSummaryDto>() is { } err) return err;

        var config = MapToConfig(vm);
        var result = await _functionManager!.DeployAsync(config, ct).ConfigureAwait(false);

        if (!result.Success)
            return OperationResult<FunctionSummaryDto>.Fail(result.Message, 400);

        var info = _functionManager.GetStatus(vm.Name);
        return info is not null
            ? OperationResult<FunctionSummaryDto>.Ok(MapToSummary(info))
            : OperationResult<FunctionSummaryDto>.Fail("Deployed but status unavailable.", 500);
    }

    public async Task<OperationResult<bool>> StartFunctionAsync(string functionName, CancellationToken ct = default)
    {
        if (FunctionManagerNotConfigured<bool>() is { } err) return err;
        var ok = await _functionManager!.StartAsync(functionName, ct).ConfigureAwait(false);
        return ok ? OperationResult<bool>.Ok(true) : OperationResult<bool>.NotFound($"Function '{functionName}' not found.");
    }

    public async Task<OperationResult<bool>> StopFunctionAsync(string functionName, CancellationToken ct = default)
    {
        if (FunctionManagerNotConfigured<bool>() is { } err) return err;
        var ok = await _functionManager!.StopAsync(functionName, ct).ConfigureAwait(false);
        return ok ? OperationResult<bool>.Ok(true) : OperationResult<bool>.NotFound($"Function '{functionName}' not found.");
    }

    public async Task<OperationResult<bool>> PauseFunctionAsync(string functionName, CancellationToken ct = default)
    {
        if (FunctionManagerNotConfigured<bool>() is { } err) return err;
        var ok = await _functionManager!.PauseAsync(functionName, ct).ConfigureAwait(false);
        return ok ? OperationResult<bool>.Ok(true) : OperationResult<bool>.NotFound($"Function '{functionName}' not found.");
    }

    public async Task<OperationResult<bool>> ResumeFunctionAsync(string functionName, CancellationToken ct = default)
    {
        if (FunctionManagerNotConfigured<bool>() is { } err) return err;
        var ok = await _functionManager!.ResumeAsync(functionName, ct).ConfigureAwait(false);
        return ok ? OperationResult<bool>.Ok(true) : OperationResult<bool>.NotFound($"Function '{functionName}' not found.");
    }

    public async Task<OperationResult<bool>> DeleteFunctionAsync(string functionName, CancellationToken ct = default)
    {
        if (FunctionManagerNotConfigured<bool>() is { } err) return err;
        var ok = await _functionManager!.DeleteAsync(functionName, ct).ConfigureAwait(false);
        return ok ? OperationResult<bool>.Ok(true) : OperationResult<bool>.NotFound($"Function '{functionName}' not found.");
    }

    // ── Mapping helpers ──────────────────────────────────────────────────────

    private static FunctionSummaryDto MapToSummary(FunctionStatusInfo info) => new()
    {
        Name              = info.Name,
        Type              = info.Type.ToString(),
        Status            = info.Status.ToString(),
        InputTopic        = info.InputTopic,
        OutputTopic       = info.OutputTopic,
        Parallelism       = info.Parallelism,
        MessagesProcessed = info.MessagesProcessed,
        ErrorCount        = info.ErrorCount,
        DeployedAt        = info.DeployedAt
    };

    private static FunctionDetailDto MapToDetail(FunctionStatusInfo info) => new()
    {
        Name              = info.Name,
        Type              = info.Type.ToString(),
        Status            = info.Status.ToString(),
        InputTopic        = info.InputTopic,
        OutputTopic       = info.OutputTopic,
        Parallelism       = info.Parallelism,
        MessagesProcessed = info.MessagesProcessed,
        ErrorCount        = info.ErrorCount,
        LastError         = info.LastError,
        DeployedAt        = info.DeployedAt
    };

    private static FunctionConfig MapToConfig(DeployFunctionViewModel vm)
    {
        var config = new FunctionConfig
        {
            Name                = vm.Name,
            InputTopic          = vm.InputTopic,
            OutputTopic         = vm.OutputTopic,
            DeadLetterTopic     = vm.DeadLetterTopic,
            Parallelism         = vm.Parallelism,
            ClassName           = vm.ClassName,
            Expression          = vm.Expression,
            KeyExpression       = vm.KeyExpression,
            AggregateExpression = vm.AggregateExpression,
            MaxRetries          = vm.MaxRetries,
            Properties          = vm.Properties ?? new()
        };

        if (Enum.TryParse<FunctionType>(vm.Type, true, out var ft))
            config.Type = ft;

        if (vm.Window is not null)
        {
            config.Window = new WindowConfig
            {
                Size = TimeSpan.TryParse(vm.Window.Size, out var s) ? s : TimeSpan.FromMinutes(5)
            };
            if (Enum.TryParse<WindowType>(vm.Window.Type, true, out var wt))
                config.Window.Type = wt;
            if (vm.Window.Slide is not null && TimeSpan.TryParse(vm.Window.Slide, out var sl))
                config.Window.Slide = sl;
            if (vm.Window.Gap is not null && TimeSpan.TryParse(vm.Window.Gap, out var g))
                config.Window.Gap = g;
            if (vm.Window.GracePeriod is not null && TimeSpan.TryParse(vm.Window.GracePeriod, out var gp))
                config.Window.GracePeriod = gp;
        }

        if (vm.Join is not null)
        {
            config.Join = new JoinConfig
            {
                RightTopic         = vm.Join.RightTopic,
                LeftKeyExpression  = vm.Join.LeftKeyExpression,
                RightKeyExpression = vm.Join.RightKeyExpression,
                Window             = TimeSpan.TryParse(vm.Join.Window, out var jw) ? jw : TimeSpan.FromMinutes(5)
            };
            if (Enum.TryParse<JoinType>(vm.Join.Type, true, out var jt))
                config.Join.Type = jt;
        }

        return config;
    }
}
