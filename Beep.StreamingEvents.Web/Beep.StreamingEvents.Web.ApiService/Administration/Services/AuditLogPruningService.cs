using Beep.StreamingEvents.Web.ApiService.Administration.Db;
using Microsoft.Extensions.Options;

namespace Beep.StreamingEvents.Web.ApiService.Administration.Services;

/// <summary>
/// Background service that prunes old audit-log entries once per day.
/// Retention configured via <c>AdminPersistence:AuditLogRetentionDays</c> (default 90).
/// </summary>
public sealed class AuditLogPruningService : BackgroundService
{
    private static readonly TimeSpan Period = TimeSpan.FromHours(24);
    private readonly IServiceProvider _services;
    private readonly ILogger<AuditLogPruningService> _log;
    private readonly int _retentionDays;

    public AuditLogPruningService(
        IServiceProvider services,
        IOptions<AdminPersistenceOptions> options,
        ILogger<AuditLogPruningService> log)
    {
        _services      = services;
        _log           = log;
        _retentionDays = options.Value?.AuditLogRetentionDays ?? 90;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period);
        await RunOnceAsync(stoppingToken).ConfigureAwait(false); // run immediately on startup
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            await RunOnceAsync(stoppingToken).ConfigureAwait(false);
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        var scope = _services.CreateAsyncScope();
        try
        {
            var db      = scope.ServiceProvider.GetRequiredService<IAdminDbContext>();
            var cutoff  = DateTime.UtcNow.AddDays(-_retentionDays);
            var deleted = await db.PruneAuditLogAsync(cutoff, ct).ConfigureAwait(false);
            if (deleted > 0)
                _log.LogInformation("Audit log pruning: removed {Count} entries older than {Cutoff:d}", deleted, cutoff);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogError(ex, "Audit log pruning failed");
        }
        finally
        {
            await scope.DisposeAsync().ConfigureAwait(false);
        }
    }
}
