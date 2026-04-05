using Spectre.Console;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

/// <summary>
/// Renders the 5-step tenant retire workflow progress.
/// </summary>
internal static class TenantRetireProgressRenderer
{
    private static readonly string[] StepLabels =
    {
        "Suspending active consumers",
        "Draining consumer groups",
        "Archiving stream data",
        "Deleting streams in namespace",
        "Removing tenant registration"
    };

    /// <summary>Renders a numbered plan preview before executing retire.</summary>
    public static void RenderPlan(string tenantId)
    {
        AnsiConsole.MarkupLine($"[yellow]Retiring tenant [[{Markup.Escape(tenantId)}]]...[/]");
        AnsiConsole.WriteLine();

        for (int i = 0; i < StepLabels.Length; i++)
            AnsiConsole.MarkupLine($"  [{i + 1}/{StepLabels.Length}] [grey]{StepLabels[i]}[/]");

        AnsiConsole.WriteLine();
    }

    /// <summary>Renders a single step as completed (with optional note).</summary>
    public static void RenderStep(int stepIndex, string? note = null)
    {
        var label = stepIndex < StepLabels.Length ? StepLabels[stepIndex] : "Unknown step";
        var suffix = note != null ? $" [grey]({Markup.Escape(note)})[/]" : string.Empty;
        AnsiConsole.MarkupLine(
            $"  [[{stepIndex + 1}/{StepLabels.Length}]] [green]✓[/] {Markup.Escape(label)}{suffix}");
    }

    /// <summary>Renders the final success banner.</summary>
    public static void RenderSuccess(string tenantId)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"[green]✓ Tenant [[{Markup.Escape(tenantId)}]] retired.[/]");
    }
}
