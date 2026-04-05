using System.Text.Json;
using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

/// <summary>
/// Renders the "event history" portion of a <c>saga describe</c> view.
/// Since <see cref="SagaInstance{TState}"/> stores only completed step names
/// (not per-step timestamps), this renderer shows the step sequence as a numbered list.
/// </summary>
public static class SagaEventHistoryRenderer
{
    /// <summary>
    /// Renders the full detail card for a saga instance.
    /// </summary>
    public static void RenderFull<TState>(SagaInstance<TState> saga)
    {
        AnsiConsole.Write(new Rule($"[bold cyan]Saga: {Markup.Escape(saga.SagaId)}[/]")
            .LeftJustified());

        // ── Metadata grid ─────────────────────────────────────────────────────
        var grid = new Grid();
        grid.AddColumn(new GridColumn().Width(20));
        grid.AddColumn();

        grid.AddRow("[grey]Name:[/]",          $"[white]{Markup.Escape(saga.SagaName)}[/]");
        grid.AddRow("[grey]Status:[/]",        StatusBadge(saga.Status));
        grid.AddRow("[grey]Correlation ID:[/]", $"[white]{Markup.Escape(saga.CorrelationId)}[/]");
        grid.AddRow("[grey]Started At:[/]",     $"[white]{saga.StartedAt:yyyy-MM-dd HH:mm:ss} UTC[/]");
        grid.AddRow("[grey]Last Updated:[/]",   $"[white]{saga.LastUpdatedAt:yyyy-MM-dd HH:mm:ss} UTC[/]");

        if (saga.CompletedAt.HasValue)
            grid.AddRow("[grey]Completed At:[/]", $"[white]{saga.CompletedAt.Value:yyyy-MM-dd HH:mm:ss} UTC[/]");

        grid.AddRow("[grey]Step Index:[/]",   $"[white]{saga.CurrentStepIndex}[/]");
        grid.AddRow("[grey]Version:[/]",      $"[white]{saga.Version}[/]");

        if (!string.IsNullOrWhiteSpace(saga.FailureReason))
            grid.AddRow("[grey]Failure Reason:[/]", $"[red]{Markup.Escape(saga.FailureReason)}[/]");

        AnsiConsole.Write(grid);
        AnsiConsole.WriteLine();

        // ── State data ────────────────────────────────────────────────────────
        AnsiConsole.Write(new Rule("[grey]State Data[/]").LeftJustified());
        var stateText = FormatState(saga.State);
        AnsiConsole.Write(new Panel(new Markup(Markup.Escape(stateText)))
        {
            Border      = BoxBorder.Rounded,
            BorderStyle = new Style(Color.Grey),
            Padding     = new Padding(1, 0)
        });
        AnsiConsole.WriteLine();

        // ── Completed steps ───────────────────────────────────────────────────
        AnsiConsole.Write(new Rule("[grey]Completed Steps[/]").LeftJustified());
        if (saga.CompletedStepNames.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey](no completed steps)[/]");
        }
        else
        {
            var histTable = new Table()
                .Border(TableBorder.Simple)
                .AddColumn(new TableColumn("[bold]#[/]").Width(4))
                .AddColumn(new TableColumn("[bold]Step Name[/]"));

            for (int i = 0; i < saga.CompletedStepNames.Count; i++)
                histTable.AddRow((i + 1).ToString(), Markup.Escape(saga.CompletedStepNames[i]));

            AnsiConsole.Write(histTable);
        }
    }

    /// <summary>
    /// Short one-line summary of a saga (for list/watch views).
    /// </summary>
    public static string FormatLine<TState>(SagaInstance<TState> saga)
        => $"{StatusIcon(saga.Status)} [white]{Markup.Escape(saga.SagaId[..Math.Min(20, saga.SagaId.Length)])}[/]" +
           $"  [grey]{Markup.Escape(saga.SagaName),-24}[/]  {StatusBadge(saga.Status),-18}  " +
           $"[grey]step={saga.CurrentStepIndex}  started={saga.StartedAt:MM-dd HH:mm}[/]";

    // ── Helpers ───────────────────────────────────────────────────────────────

    public static string StatusBadge(SagaStatus status) => status switch
    {
        SagaStatus.Running          => "[bold green]● Running[/]",
        SagaStatus.WaitingForReply  => "[bold blue]⏳ Waiting[/]",
        SagaStatus.Compensating     => "[bold yellow]↩ Compensating[/]",
        SagaStatus.Compensated      => "[yellow]✓ Compensated[/]",
        SagaStatus.Completed        => "[bold green]✓ Completed[/]",
        SagaStatus.Failed           => "[bold red]✗ Failed[/]",
        SagaStatus.TimedOut         => "[bold red]⏰ TimedOut[/]",
        SagaStatus.NotStarted       => "[grey]○ NotStarted[/]",
        _                           => $"[grey]{status}[/]"
    };

    private static string StatusIcon(SagaStatus status) => status switch
    {
        SagaStatus.Running         => "[green]→[/]",
        SagaStatus.Completed       => "[green]✓[/]",
        SagaStatus.Failed          => "[red]✗[/]",
        SagaStatus.TimedOut        => "[red]⏰[/]",
        SagaStatus.Compensating    => "[yellow]↩[/]",
        _                          => "[grey]·[/]"
    };

    private static string FormatState<TState>(TState state)
    {
        if (state is JsonElement je)
        {
            try
            {
                return JsonSerializer.Serialize(je, new JsonSerializerOptions { WriteIndented = true });
            }
            catch { /* fall through */ }
        }

        if (state is null) return "(null)";

        try
        {
            return JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true });
        }
        catch
        {
            return state.ToString() ?? "(unknown)";
        }
    }
}
