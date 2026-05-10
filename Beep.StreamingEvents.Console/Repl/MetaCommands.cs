using Spectre.Console;
using System.Diagnostics;

using TheTechIdea.Beep.StreamandEvents.Script;

namespace TheTechIdea.Beep.StreamandEvents.Console.Repl;

/// <summary>Result of attempting to handle a REPL input line as a meta-command.</summary>
internal enum MetaResult
{
    /// <summary>Input was not a meta-command; dispatch to CommandDispatch.</summary>
    NotHandled,
    /// <summary>Meta-command was handled; skip dispatcher.</summary>
    Handled,
    /// <summary>User requested exit; break the REPL loop.</summary>
    Exit
}

/// <summary>
/// Handles REPL-only meta-commands (help, history, use, set, alias, run, time, !, …).
/// Returns <see cref="MetaResult.NotHandled"/> for lines that should be passed to CommandDispatch.
/// </summary>
internal static class MetaCommands
{
    public static async Task<MetaResult> HandleAsync(
        string           input,
        ScriptContext      context,
        CommandHistory      history,
        ScriptVariables    vars,
        CommandAliases      aliases,
        ScriptRunner     scripts,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(input))
            return MetaResult.Handled;          // blank line → no-op, skip dispatcher

        var parts = input.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var cmd  = parts[0].ToLowerInvariant();
        var rest = parts.Length > 1 ? parts[1].Trim() : "";

        // ── REPL meta-commands ───────────────────────────────────────────────
        if (cmd is "exit" or "quit")
            return HandleExit();

        if (cmd == "clear")
            return HandleClear();

        if (cmd == "help")
            return await HandleHelpAsync(rest, ct).ConfigureAwait(false);

        if (cmd == "history")
            return HandleHistory(rest, history);

        if (cmd == "version")
            return HandleVersion();

        if (cmd == "env")
            return HandleEnv(vars);

        if (cmd == "aliases")
            return HandleAliases(aliases);

        if (cmd == "use")
            return HandleUse(rest, context);

        if (cmd == "unuse")
            return HandleUnuse(context);

        if (cmd == "set")
            return HandleSet(rest, vars);

        if (cmd == "alias")
            return HandleAlias(rest, aliases);

        if (cmd == "run")
            return await HandleRunAsync(rest, context, vars, aliases, scripts, ct).ConfigureAwait(false);

        if (cmd == "time")
            return await HandleTimeAsync(rest, ct).ConfigureAwait(false);

        // !<n> — re-run a history entry by index
        if (cmd.StartsWith('!') && string.IsNullOrEmpty(rest))
            return await HandleBangAsync(cmd[1..], history, ct).ConfigureAwait(false);

        return MetaResult.NotHandled;
    }

    // ── Handlers ─────────────────────────────────────────────────────────────

    private static MetaResult HandleExit()
    {
        AnsiConsole.MarkupLine("[grey]Goodbye.[/]");
        return MetaResult.Exit;
    }

    private static MetaResult HandleClear()
    {
        AnsiConsole.Clear();
        return MetaResult.Handled;
    }

    private static async Task<MetaResult> HandleHelpAsync(string topic, CancellationToken ct)
    {
        string[] helpArgs;
        if (string.IsNullOrEmpty(topic))
        {
            helpArgs = new[] { "--help" };
        }
        else
        {
            var topicParts = topic.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            helpArgs = topicParts.Concat(new[] { "--help" }).ToArray();
        }
        await CommandDispatch.RunAsync(helpArgs).ConfigureAwait(false);
        return MetaResult.Handled;
    }

    private static MetaResult HandleHistory(string arg, CommandHistory history)
    {
        if (arg.Equals("clear", StringComparison.OrdinalIgnoreCase))
        {
            history.Clear();
            AnsiConsole.MarkupLine("[grey]History cleared.[/]");
            return MetaResult.Handled;
        }

        int n = int.TryParse(arg, out int parsed) ? parsed : 20;
        var entries = history.GetIndexed(last: n);

        var table = new Table()
            .Border(TableBorder.Simple)
            .AddColumn("[dim]#[/]")
            .AddColumn("[dim]Command[/]");

        foreach (var (idx, line) in entries)
            table.AddRow($"[dim]{idx}[/]", Markup.Escape(line));

        AnsiConsole.Write(table);
        return MetaResult.Handled;
    }

    private static MetaResult HandleVersion()
    {
        var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "dev";
        AnsiConsole.MarkupLine($"[bold aqua]beep-stream[/] v[yellow]{v}[/]");
        return MetaResult.Handled;
    }

    private static MetaResult HandleEnv(ScriptVariables vars)
    {
        var all = vars.GetAll();
        if (all.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey](no variables set)[/]");
            return MetaResult.Handled;
        }

        var table = new Table()
            .Border(TableBorder.Simple)
            .AddColumn("[dim]Variable[/]")
            .AddColumn("[dim]Value[/]");

        foreach (var (k, v) in all)
            table.AddRow($"[aqua]{Markup.Escape(k)}[/]", Markup.Escape(v));

        AnsiConsole.Write(table);
        return MetaResult.Handled;
    }

    private static MetaResult HandleAliases(CommandAliases aliases)
    {
        var all = aliases.GetAll();
        if (all.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey](no aliases defined)[/]");
            return MetaResult.Handled;
        }

        var table = new Table()
            .Border(TableBorder.Simple)
            .AddColumn("[dim]Alias[/]")
            .AddColumn("[dim]Expansion[/]");

        foreach (var (k, v) in all)
            table.AddRow($"[aqua]{Markup.Escape(k)}[/]", Markup.Escape(v));

        AnsiConsole.Write(table);
        return MetaResult.Handled;
    }

    private static MetaResult HandleUse(string rest, ScriptContext context)
    {
        var parts = rest.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            AnsiConsole.MarkupLine("[yellow]Usage:[/] use node|tenant|topic <value>");
            return MetaResult.Handled;
        }

        switch (parts[0].ToLowerInvariant())
        {
            case "node":   context.SetNode(parts[1]);   break;
            case "tenant": context.SetTenant(parts[1]); break;
            case "topic":  context.SetTopic(parts[1]);  break;
            default:
                AnsiConsole.MarkupLine($"[red]Unknown context type:[/] {Markup.Escape(parts[0])}");
                break;
        }
        return MetaResult.Handled;
    }

    private static MetaResult HandleUnuse(ScriptContext context)
    {
        context.Clear();
        AnsiConsole.MarkupLine("[grey]Context cleared.[/]");
        return MetaResult.Handled;
    }

    private static MetaResult HandleSet(string rest, ScriptVariables vars)
    {
        var parts = rest.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            AnsiConsole.MarkupLine("[yellow]Usage:[/] set <NAME> <value>");
            return MetaResult.Handled;
        }
        vars.Set(parts[0], parts[1]);
        AnsiConsole.MarkupLine($"[dim]${Markup.Escape(parts[0])} = {Markup.Escape(parts[1])}[/]");
        return MetaResult.Handled;
    }

    private static MetaResult HandleAlias(string rest, CommandAliases aliases)
    {
        var parts = rest.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            AnsiConsole.MarkupLine("[yellow]Usage:[/] alias <shortcut> <expansion>");
            return MetaResult.Handled;
        }
        aliases.Define(parts[0], parts[1]);
        AnsiConsole.MarkupLine($"[dim]{Markup.Escape(parts[0])} → {Markup.Escape(parts[1])}[/]");
        return MetaResult.Handled;
    }

    private static async Task<MetaResult> HandleRunAsync(
        string         file,
        ScriptContext    ctx,
        ScriptVariables  vars,
        CommandAliases    aliases,
        ScriptRunner   scripts,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(file))
        {
            AnsiConsole.MarkupLine("[yellow]Usage:[/] run <file.beep>");
            return MetaResult.Handled;
        }

        var stats = await scripts.RunAsync(
            file.Trim('"').Trim('\''),
            context: ctx,
            vars: vars,
            aliases: aliases,
            output: msg => AnsiConsole.MarkupLine($"[red]{Markup.Escape(msg)}[/]"),
            ct: ct).ConfigureAwait(false);

        AnsiConsole.MarkupLine(
            $"[dim]Script done — {stats.Succeeded}/{stats.TotalLines} " +
            $"succeeded in {stats.Elapsed.TotalMilliseconds:F0}ms[/]");
        return MetaResult.Handled;
    }

    private static async Task<MetaResult> HandleTimeAsync(string rest, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rest))
        {
            AnsiConsole.MarkupLine("[yellow]Usage:[/] time <command...>");
            return MetaResult.Handled;
        }

        var sw   = Stopwatch.StartNew();
        var args = ShellSplit(rest);
        await CommandDispatch.RunAsync(args).ConfigureAwait(false);
        sw.Stop();
        AnsiConsole.MarkupLine($"[dim]Elapsed: {sw.Elapsed.TotalMilliseconds:F1}ms[/]");
        return MetaResult.Handled;
    }

    private static async Task<MetaResult> HandleBangAsync(
        string      indexStr,
        CommandHistory history,
        CancellationToken ct)
    {
        if (!int.TryParse(indexStr, out int idx))
        {
            AnsiConsole.MarkupLine("[red]Usage:[/] !<number>");
            return MetaResult.Handled;
        }

        var entry = history.GetEntry(idx);
        if (entry == null)
        {
            AnsiConsole.MarkupLine($"[red]No history entry #{idx}[/]");
            return MetaResult.Handled;
        }

        AnsiConsole.MarkupLine($"[dim]↑ {Markup.Escape(entry)}[/]");
        await CommandDispatch.RunAsync(ShellSplit(entry)).ConfigureAwait(false);
        return MetaResult.Handled;
    }

    // ── Shell argument splitter (shared with BeepRepl and ScriptRunner) ───────

    /// <summary>
    /// Splits a shell-like command line into tokens, respecting single and double quotes.
    /// Example: <c>produce orders '{"id":1}'</c> → <c>["produce", "orders", "{\"id\":1}"]</c>
    /// </summary>
    internal static string[] ShellSplit(string input)
    {
        var args       = new List<string>();
        var current    = new System.Text.StringBuilder();
        bool inSingle  = false;
        bool inDouble  = false;

        foreach (char c in input)
        {
            if (c == '\'' && !inDouble) { inSingle = !inSingle; continue; }
            if (c == '"'  && !inSingle) { inDouble = !inDouble; continue; }

            if (c == ' ' && !inSingle && !inDouble)
            {
                if (current.Length > 0) { args.Add(current.ToString()); current.Clear(); }
                continue;
            }
            current.Append(c);
        }

        if (current.Length > 0) args.Add(current.ToString());
        return args.ToArray();
    }
}
