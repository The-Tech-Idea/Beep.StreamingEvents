using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Saga;

/// <summary>
/// beep-stream saga describe &lt;sagaId&gt;
/// Shows full detail of a saga instance including state data and completed steps.
/// </summary>
internal sealed class SagaDescribeCommand : AsyncCommand<SagaDescribeCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<sagaId>")]
        [Description("The saga instance ID to describe.")]
        public string SagaId { get; init; } = string.Empty;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        var result = await admin.GetSagaDetailAsync(settings.SagaId, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(result.ErrorMessage ?? "Not found")}[/]");
            return 1;
        }

        var saga = result.Value!;

        // ── Header panel ──────────────────────────────────────────────────────
        var panelContent =
            $"[grey]ID:[/]       [white]{Markup.Escape(saga.SagaId)}[/]\n" +
            $"[grey]Type:[/]     [white]{Markup.Escape(saga.SagaType)}[/]\n" +
            $"[grey]Status:[/]   {SagaListCommand.StatusBadge(saga.Status)}\n" +
            $"[grey]Step:[/]     {Markup.Escape(saga.CurrentStep ?? "—")}\n" +
            $"[grey]Started:[/]  {saga.StartedAt:yyyy-MM-dd HH:mm:ss} UTC" +
            (saga.CompletedAt.HasValue
                ? $"\n[grey]Completed:[/] {saga.CompletedAt.Value:yyyy-MM-dd HH:mm:ss} UTC"
                : string.Empty) +
            (saga.FailureReason != null
                ? $"\n[grey]Error:[/]    [red]{Markup.Escape(saga.FailureReason)}[/]"
                : string.Empty);

        AnsiConsole.Write(new Panel(panelContent)
        {
            Header  = new PanelHeader("[bold cyan] Saga Details [/]"),
            Border  = BoxBorder.Rounded,
            Padding = new Padding(1, 0)
        });

        // ── Steps table ───────────────────────────────────────────────────────
        if (saga.Steps.Count > 0)
        {
            AnsiConsole.WriteLine();
            var stepsTable = new Table()
                .Title("[grey]Execution Steps[/]")
                .Border(TableBorder.Simple)
                .AddColumn(new TableColumn("[bold]Step[/]").LeftAligned())
                .AddColumn(new TableColumn("[bold]Status[/]").Centered())
                .AddColumn(new TableColumn("[bold]Started[/]").Centered())
                .AddColumn(new TableColumn("[bold]Completed[/]").Centered())
                .AddColumn(new TableColumn("[bold]Error[/]").LeftAligned());

            foreach (var step in saga.Steps)
            {
                stepsTable.AddRow(
                    Markup.Escape(step.StepName),
                    SagaListCommand.StatusBadge(step.Status),
                    step.StartedAt.HasValue   ? step.StartedAt.Value.ToString("HH:mm:ss")   : "—",
                    step.CompletedAt.HasValue ? step.CompletedAt.Value.ToString("HH:mm:ss") : "—",
                    step.ErrorMessage != null ? $"[red]{Markup.Escape(step.ErrorMessage)}[/]" : "");
            }

            AnsiConsole.Write(stepsTable);
        }

        return 0;
    }
}
