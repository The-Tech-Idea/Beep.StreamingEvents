using System;
using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class OperatorActionRenderer
{
    public static void RenderFailure<T>(OperatorActionResult<T> result, string fallbackSummary)
    {
        var summary = string.IsNullOrWhiteSpace(result.Summary) ? fallbackSummary : result.Summary;
        var color = result.ErrorCategory == OperatorErrorCategory.Conflict ? "yellow" : "red";

        AnsiConsole.MarkupLine($"[{color}]{Markup.Escape(summary)}[/]");

        foreach (var issue in result.ValidationIssues)
        {
            var message = string.IsNullOrWhiteSpace(issue.Field)
                ? issue.Message
                : $"{issue.Field}: {issue.Message}";
            AnsiConsole.MarkupLine($"  [grey]-[/] {Markup.Escape(message)}");
        }

        if (!string.IsNullOrWhiteSpace(result.Detail)
            && !string.Equals(result.Detail, summary, StringComparison.OrdinalIgnoreCase))
        {
            AnsiConsole.MarkupLine($"[grey]{Markup.Escape(result.Detail)}[/]");
        }
    }

    public static void RenderWarnings<T>(OperatorActionResult<T> result)
    {
        foreach (var warning in result.Warnings)
            AnsiConsole.MarkupLine($"[yellow]{Markup.Escape(warning)}[/]");
    }
}