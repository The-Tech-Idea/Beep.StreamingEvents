using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Health;

/// <summary>
/// Reports system-level health: memory usage and process uptime.
/// Uses only cross-platform .NET APIs (Process, GC) — no WMI or P/Invoke.
/// Warning when working set exceeds 512 MB.
/// </summary>
public sealed class SystemHealthContributor : IHealthContributor
{
    private const long WarnMemBytes = 512L * 1024 * 1024;

    public string Name => "System";

    public Task<HealthCheckResult> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            var proc     = Process.GetCurrentProcess();
            var memBytes = proc.WorkingSet64;
            var uptime   = DateTime.UtcNow - proc.StartTime.ToUniversalTime();
            var memMb    = memBytes / (1024.0 * 1024.0);
            var gcMem    = GC.GetTotalMemory(forceFullCollection: false);

            var status = memBytes > WarnMemBytes ? HealthStatus.Warning : HealthStatus.Healthy;
            var detail = $"{memMb:F0} MB RSS, GC {gcMem / (1024.0 * 1024.0):F0} MB, "
                       + $"uptime {(int)uptime.TotalHours}h {uptime.Minutes}m";

            return Task.FromResult(new HealthCheckResult(status, detail));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new HealthCheckResult(HealthStatus.Unhealthy, ex.Message));
        }
    }
}
