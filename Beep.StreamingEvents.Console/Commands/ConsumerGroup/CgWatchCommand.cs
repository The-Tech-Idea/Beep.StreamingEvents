using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.ConsumerGroup;

/// <summary>
/// beep-stream cg watch [&lt;group&gt;]
/// Live refreshing lag dashboard — updates every 1 second until Ctrl-C.
/// </summary>
internal sealed class CgWatchCommand : AsyncCommand<CgWatchCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "[group]")]
        [Description("Optional: filter to a single consumer group for detailed per-partition view.")]
        public string? Group { get; init; }

        [CommandOption("--interval <ms>")]
        [Description("Refresh interval in milliseconds (default: 1000).")]
        public int IntervalMs { get; init; } = 1000;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var storage = PlatformHost.Services.GetService<IStreamStorageProvider>();
        var admin   = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        if (storage == null)
        {
            AnsiConsole.MarkupLine("[yellow]Storage provider unavailable — cannot watch lag.[/]");
            return 1;
        }

        var lagSvc   = new LagCalculatorService(storage);
        var interval = TimeSpan.FromMilliseconds(Math.Max(200, settings.IntervalMs));

        await AnsiConsole.Live(new Panel("[grey]Initialising...[/]"))
            .StartAsync(async ctx =>
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    try
                    {
                        var snapshot = new List<(string GroupId, IReadOnlyList<PartitionLag> Lags)>();

                        // Resolve groups to watch
                        IEnumerable<string> groups;
                        if (!string.IsNullOrWhiteSpace(settings.Group))
                        {
                            groups = [settings.Group!];
                        }
                        else
                        {
                            var cgResult = await admin.GetConsumerGroupsAsync(
                                new PaginationRequest { Page = 1, PageSize = 1000 }, cancellationToken);
                            groups = cgResult.IsSuccess
                                ? cgResult.Value!.Items.Select(g => g.GroupId)
                                : [];
                        }

                        foreach (var gid in groups)
                        {
                            try
                            {
                                var lags = await lagSvc.ComputeAsync(gid, cancellationToken)
                                    .ConfigureAwait(false);
                                snapshot.Add((gid, lags));
                            }
                            catch { /* skip on error */ }
                        }

                        if (snapshot.Count == 0)
                        {
                            ctx.UpdateTarget(new Panel("[grey]No consumer groups found. Press Ctrl-C to exit.[/]"));
                        }
                        else
                        {
                            ctx.UpdateTarget(
                                LagDashboardRenderer.BuildWatchPanel(snapshot, DateTime.UtcNow));
                        }
                    }
                    catch (OperationCanceledException) { break; }
                    catch (Exception ex)
                    {
                        ctx.UpdateTarget(new Panel($"[red]Error:[/] {Markup.Escape(ex.Message)}"));
                    }

                    try { await Task.Delay(interval, cancellationToken).ConfigureAwait(false); }
                    catch (OperationCanceledException) { break; }
                }
            });

        AnsiConsole.MarkupLine("[grey]Watch stopped.[/]");
        return 0;
    }
}
