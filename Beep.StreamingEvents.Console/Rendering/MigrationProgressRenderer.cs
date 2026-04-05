using Spectre.Console;
using System;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

/// <summary>
/// Renders migration step pipeline and per-item progress for the storage migrate command.
/// </summary>
internal static class MigrationProgressRenderer
{
    private static readonly string[] _stepNames = new[]
    {
        "Connect source",
        "Connect destination",
        "List topics",
        "Copy messages",
        "Copy consumer offsets",
        "Verify"
    };

    public static void RenderStep(int stepIndex, int total, string stepName, bool done, bool active)
    {
        var status = done   ? "[green]✓[/]"
                   : active ? "[yellow]►[/]"
                            : "[grey]○[/]";
        AnsiConsole.MarkupLine($"  {status} Step {stepIndex + 1}/{total}: {stepName}");
    }

    public static void RenderStepPipeline(int currentStep, int totalSteps, bool[] done)
    {
        AnsiConsole.Clear();
        AnsiConsole.MarkupLine("[bold underline]Migration Steps[/]");
        AnsiConsole.WriteLine();
        for (int i = 0; i < _stepNames.Length && i < totalSteps; i++)
        {
            bool isDone   = i < done.Length && done[i];
            bool isActive = i == currentStep;
            RenderStep(i, totalSteps, _stepNames[i], isDone, isActive);
        }
        AnsiConsole.WriteLine();
    }

    public static void RenderProgress(
        string label,
        long current,
        long total,
        long itemsPerSec,
        TimeSpan eta)
    {
        var pct = total > 0 ? (double)current / total * 100 : 0;
        var bar = BuildBar(pct, width: 30);
        var etaStr = eta == TimeSpan.MaxValue ? "∞"
                   : eta.TotalSeconds < 60    ? $"{eta.TotalSeconds:F0}s"
                                              : $"{eta:mm\\:ss}";

        AnsiConsole.MarkupLine(
            $"  [cyan]{label,-20}[/] {bar} [yellow]{pct,5:F1}%[/]  " +
            $"{current}/{total}  [grey]{itemsPerSec} msg/s  ETA {etaStr}[/]");
    }

    public static void RenderTopicProgress(
        string topic,
        int currentPartition,
        int totalPartitions,
        long copiedMsgs,
        long totalMsgs)
    {
        var pct = totalMsgs > 0 ? (double)copiedMsgs / totalMsgs * 100 : 100;
        var bar = BuildBar(pct, width: 20);
        AnsiConsole.MarkupLine(
            $"    [dim]topic:[/] [blue]{topic,-30}[/]  " +
            $"[dim]partition[/] {currentPartition}/{totalPartitions}  " +
            $"{bar} {copiedMsgs}/{totalMsgs}");
    }

    public static void RenderMigrationSummary(
        string fromProvider,
        string toProvider,
        int topicCount,
        long messageCount,
        long offsetCount,
        bool verified,
        TimeSpan elapsed)
    {
        AnsiConsole.WriteLine();
        var rule = new Rule("[bold green]Migration Complete[/]");
        AnsiConsole.Write(rule);
        AnsiConsole.MarkupLine($"  [dim]Source  :[/] [cyan]{fromProvider}[/]");
        AnsiConsole.MarkupLine($"  [dim]Dest    :[/] [cyan]{toProvider}[/]");
        AnsiConsole.MarkupLine($"  [dim]Topics  :[/] {topicCount}");
        AnsiConsole.MarkupLine($"  [dim]Messages:[/] {messageCount:N0}");
        AnsiConsole.MarkupLine($"  [dim]Offsets :[/] {offsetCount}");
        AnsiConsole.MarkupLine($"  [dim]Elapsed :[/] {elapsed:mm\\:ss\\.ff}");
        AnsiConsole.MarkupLine(
            verified
                ? "  [green]✓ Verification passed[/]"
                : "  [yellow]⚠ Verification skipped[/]");
        AnsiConsole.WriteLine();
    }

    private static string BuildBar(double pct, int width)
    {
        var filled = (int)Math.Round(pct / 100 * width);
        filled = Math.Clamp(filled, 0, width);
        return "[green]" + new string('█', filled) + "[/]" + new string('░', width - filled);
    }
}
