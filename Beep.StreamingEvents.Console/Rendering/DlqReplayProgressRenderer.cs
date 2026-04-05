using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

/// <summary>
/// Renders a live progress panel during a DLQ replay operation.
/// </summary>
public static class DlqReplayProgressRenderer
{
    /// <summary>
    /// Runs an action that receives a progress reporter and shows a live replay panel.
    /// <para>
    /// The <paramref name="work"/> delegate receives:
    ///   - <c>Action&lt;int, int, int, int&gt;</c> — update(reprocessed, skipped, failed, total)
    /// </para>
    /// </summary>
    public static async Task RunAsync(
        string dlqTopic,
        string targetTopic,
        int maxMessages,
        Func<Action<int, int, int, int>, Task<DlqReprocessResult>> work,
        CancellationToken ct = default)
    {
        await AnsiConsole.Live(BuildPanel(dlqTopic, targetTopic, 0, 0, 0, maxMessages))
            .AutoClear(false)
            .StartAsync(async ctx =>
            {
                void UpdateDisplay(int reprocessed, int skipped, int failed, int total)
                {
                    ctx.UpdateTarget(BuildPanel(dlqTopic, targetTopic, reprocessed, skipped, failed, total));
                }

                var result = await work(UpdateDisplay);

                // Final update
                ctx.UpdateTarget(BuildPanel(
                    dlqTopic, targetTopic,
                    result.Reprocessed, result.Skipped, result.Failed,
                    result.Reprocessed + result.Skipped + result.Failed,
                    finished: true));
            });
    }

    private static Panel BuildPanel(
        string dlqTopic, string targetTopic,
        int reprocessed, int skipped, int failed,
        int total,
        bool finished = false)
    {
        int done = reprocessed + skipped + failed;
        double pct = total > 0 ? Math.Min(1.0, (double)done / total) : 0.0;

        var grid = new Grid()
            .AddColumn()
            .AddColumn();

        grid.AddRow("[grey]DLQ Topic:[/]",    $"[cyan]{Markup.Escape(dlqTopic)}[/]");
        grid.AddRow("[grey]Target:[/]",       $"[cyan]{Markup.Escape(targetTopic)}[/]");
        grid.AddRow("[grey]Replayed:[/]",     $"[green]{reprocessed}[/]");
        grid.AddRow("[grey]Skipped:[/]",      $"[yellow]{skipped}[/]");
        grid.AddRow("[grey]Failed:[/]",       $"[red]{failed}[/]");

        var bar = new BreakdownChart()
            .Width(60)
            .HideTags()
            .AddItem("Done",    done,  Color.Green)
            .AddItem("Remain",  Math.Max(0, total - done), Color.Grey);

        var status = finished
            ? "[bold green]✔  Replay complete[/]"
            : $"[bold]{done}/{total}[/] ({pct:P0})";

        return new Panel(new Rows(grid, new Rule(), bar, new Markup(status)))
            .Header("[bold yellow]DLQ Replay Progress[/]")
            .Border(BoxBorder.Rounded)
            .Padding(1, 0);
    }
}
