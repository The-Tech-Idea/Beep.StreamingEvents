using Spectre.Console;
using Spectre.Console.Cli;
using System.ComponentModel;
using TheTechIdea.Beep.StreamandEvents.Console.Repl;
using TheTechIdea.Beep.StreamandEvents.Script;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Script;

/// <summary>
/// Headless script execution command: <c>beep-stream run &lt;file.beep&gt;</c>
///
/// Reads the script file line by line, skips comments (<c>#</c>) and blank lines,
/// then dispatches each command through <see cref="CommandDispatch.RunAsync"/>.
/// </summary>
[Description("Execute a .beep script file line by line")]
public sealed class RunScriptCommand : AsyncCommand<RunScriptCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<file>")]
        [Description("Path to the .beep script file to execute")]
        public string FilePath { get; set; } = "";

        [CommandOption("--abort-on-error|-a")]
        [Description("Stop execution when a command returns a non-zero exit code (default: false)")]
        public bool AbortOnError { get; set; } = false;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var runner = new ScriptRunner(new CommandDispatchAdapter());
        try
        {
            var stats = await runner.RunAsync(
                settings.FilePath,
                abortOnError: settings.AbortOnError,
                output: msg => AnsiConsole.MarkupLine($"[red]{Markup.Escape(msg)}[/]"),
                ct: cancellationToken);

            AnsiConsole.MarkupLine(
                $"[dim]Script complete — {stats.Succeeded}/{stats.TotalLines} lines " +
                $"succeeded in {stats.Elapsed.TotalMilliseconds:F0}ms[/]");

            return stats.Failed > 0 ? 1 : 0;
        }
        catch (FileNotFoundException ex)
        {
            AnsiConsole.MarkupLine($"[red]Script file not found:[/] {Markup.Escape(ex.Message)}");
            return 1;
        }
    }
}
