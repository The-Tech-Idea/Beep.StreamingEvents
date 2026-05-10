using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Console.Repl;
using TheTechIdea.Beep.StreamandEvents.Script;

namespace TheTechIdea.Beep.StreamandEvents.Console;

/// <summary>
/// Interactive REPL shell (Phase 12).
/// Started when beep-stream is invoked with no arguments, or with the "repl" argument.
///
/// Features:
/// <list type="bullet">
///   <item>Persistent history across sessions (↑/↓ navigation)</item>
///   <item>Tab completion for all commands, sub-commands, and flag values</item>
///   <item>REPL variables ($VAR substitution)</item>
///   <item>Aliases for shortcut commands</item>
///   <item>Context scoping via "use tenant / topic / node"</item>
///   <item>.beep script execution via "run &lt;file&gt;"</item>
/// </list>
/// </summary>
public static class BeepRepl
{
    public static async Task<int> RunAsync(string[] args)
    {
        // Build host once — PlatformHost.Build is idempotent.
        PlatformHost.Build(args);

        // ── Initialise REPL components ────────────────────────────────────────
        var context = new ScriptContext();
        var history = new CommandHistory();
        var vars    = new ScriptVariables();
        var aliases = new CommandAliases();
        var scripts = new ScriptRunner(new CommandDispatchAdapter());

        // Register tab-completion handler with ReadLine
        TabCompleter.Register();

        // Load persisted history and seed ReadLine's internal buffer (↑/↓ navigation)
        history.Load();
        var savedHistory = history.ToReadLineList();
        if (savedHistory.Count > 0)
            ReadLine.AddHistory(savedHistory.ToArray());
        ReadLine.HistoryEnabled = true;

        // Render the welcome banner (shows version, topic count, tip-of-day)
        await WelcomeBanner.RenderAsync().ConfigureAwait(false);

        // Prime tab completions with live topic names (best-effort, non-blocking)
        _ = TabCompleter.RefreshTopicsAsync();

        // ── Main REPL loop ───────────────────────────────────────────────────
        while (true)
        {
            string? input;
            try
            {
                var prompt = context.BuildPrompt();
                input = ReadLine.Read(prompt);
            }
            catch (Exception)
            {
                // Ctrl+C or unexpected interruption — continue the loop
                AnsiConsole.WriteLine();
                continue;
            }

            // null = EOF (Ctrl+D on Unix / terminal closed)
            if (input == null) break;

            input = input.Trim();
            if (string.IsNullOrEmpty(input)) continue;

            // ── Meta-command handling ─────────────────────────────────────────
            var metaResult = await MetaCommands.HandleAsync(
                input, context, history, vars, aliases, scripts).ConfigureAwait(false);

            if (metaResult == MetaResult.Exit)
                break;

            if (metaResult == MetaResult.Handled)
            {
                // Record even meta-commands (except blank) to history
                history.Add(input);
                ReadLine.AddHistory(new[] { input });
                continue;
            }

            // ── Command dispatch ──────────────────────────────────────────────
            // Apply transformations: context topic prefix → tenant prefix → vars → aliases
            var line  = aliases.Resolve(vars.Expand(
                context.ApplyTenantContext(context.ApplyTopicContext(input))));
            var parts = MetaCommands.ShellSplit(line);

            if (parts.Length > 0)
            {
                try
                {
                    await CommandDispatch.RunAsync(parts).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(ex.Message)}");
                }
            }

            history.Add(input);
            ReadLine.AddHistory(new[] { input });
        }

        // Persist session history for next run
        await history.SaveAsync().ConfigureAwait(false);
        return 0;
    }
}
