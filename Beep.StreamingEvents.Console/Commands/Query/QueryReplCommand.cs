using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Query;

/// <summary>beep-stream query repl — interactive BeepQL REPL</summary>
internal sealed class QueryReplCommand : AsyncCommand
{
    public override async Task<int> ExecuteAsync(CommandContext context)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        AnsiConsole.MarkupLine("[bold]BeepQL REPL[/]  — type queries, [grey]'exit'[/] to quit, [grey]'explain <ql>'[/] for plans");
        AnsiConsole.WriteLine();

        while (true)
        {
            var input = AnsiConsole.Prompt(new TextPrompt<string>("[cyan]beepql>[/] ").AllowEmpty());

            if (string.IsNullOrWhiteSpace(input))
                continue;

            if (input.Equals("exit", StringComparison.OrdinalIgnoreCase) ||
                input.Equals("quit", StringComparison.OrdinalIgnoreCase))
                break;

            if (input.StartsWith("explain ", StringComparison.OrdinalIgnoreCase))
            {
                var ql = input["explain ".Length..].Trim();
                var plan = await admin.ExplainQueryAsync(ql).ConfigureAwait(false);
                if (plan.IsSuccess)
                    Rendering.QueryResultRenderer.RenderPlan(plan.Value!);
                else
                    AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(plan.ErrorMessage ?? "Explain failed")}");

                continue;
            }

            var result = await admin.ExecuteQueryAsync(input).ConfigureAwait(false);
            if (result.IsSuccess)
                Rendering.QueryResultRenderer.Render(result.Value!);
            else
                AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Query failed")}");
        }

        return 0;
    }
}
