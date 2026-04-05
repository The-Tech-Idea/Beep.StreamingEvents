using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Outbox;

/// <summary>
/// beep-stream outbox stats
/// Shows outbox statistics: pending count, attempt distribution, oldest pending entry.
/// </summary>
internal sealed class OutboxStatsCommand : AsyncCommand<OutboxStatsCommand.Settings>
{
    public sealed class Settings : CommandSettings { }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var store = PlatformHost.Services.GetService<IOutboxStore>();
        if (store == null)
        {
            AnsiConsole.MarkupLine("[red]Outbox store is not available.[/]");
            return 1;
        }

        // Fetch all pending records (no upper limit for stats)
        var pending = await store.FetchPendingAsync(int.MaxValue, cancellationToken);

        // Attempt distribution
        int maxAttempts  = pending.Count > 0 ? pending.Max(r => r.AttemptCount) : 0;
        double avgAttempts = pending.Count > 0 ? pending.Average(r => (double)r.AttemptCount) : 0.0;
        DateTime? oldest  = pending.Count > 0 ? pending.Min(r => r.CreatedAt) : null;

        int totalCount = pending.Count;

        OutboxProgressRenderer.RenderStats(
            pendingCount: pending.Count,
            totalCount:   totalCount,
            oldestPending: oldest,
            avgAttempts:  avgAttempts,
            maxAttempts:  maxAttempts);

        // ── Attempt distribution breakdown ────────────────────────────────────
        if (pending.Count > 0)
        {
            AnsiConsole.WriteLine();
            var dist = pending
                .GroupBy(r => r.AttemptCount)
                .OrderBy(g => g.Key)
                .ToList();

            AnsiConsole.MarkupLine("[grey]Attempt distribution:[/]");
            foreach (var g in dist)
            {
                var bar = new string('█', Math.Min(g.Count(), 40));
                var badge = g.Key switch
                {
                    <= 1 => $"[white]{g.Key:D2}[/]",
                    <= 2 => $"[yellow]{g.Key:D2}[/]",
                    _    => $"[red]{g.Key:D2}[/]"
                };
                AnsiConsole.MarkupLine($"  attempt {badge}: [grey]{bar}[/] {g.Count()}");
            }
        }

        return 0;
    }
}
