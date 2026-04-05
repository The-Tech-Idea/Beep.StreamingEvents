using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Script;

/// <summary>Summary statistics returned after running a .beep script file.</summary>
/// <param name="TotalLines">Total (non-comment, non-blank) lines executed.</param>
/// <param name="Succeeded">Lines that exited with code 0.</param>
/// <param name="Failed">Lines that exited with a non-zero code.</param>
/// <param name="Elapsed">Wall-clock time for the whole script.</param>
public sealed record ScriptStats(int TotalLines, int Succeeded, int Failed, TimeSpan Elapsed);

/// <summary>
/// Reads a <c>.beep</c> script file line by line and dispatches each command through
/// <see cref="IScriptDispatcher"/>.
///
/// <para><b>P6-04 G-1 — No authorization gate:</b> The script layer does not perform any
/// authentication or authorization check. Commands run with the same privileges as the
/// hosting process. An optional <c>ICommandAuthorizationPolicy</c> should be introduced
/// before accepting scripts from untrusted sources.</para>
///
/// <para><b>P6-04 G-3 — No iteration guard:</b> There is no line-count limit or wall-clock
/// timeout on <see cref="RunAsync"/>. A very large or malicious script can occupy a
/// dispatcher thread indefinitely (until <see cref="CancellationToken"/> is triggered).</para>
///
/// Script syntax:
/// <list type="bullet">
///   <item>Lines starting with <c>#</c> and blank lines are skipped.</item>
///   <item>Quoted strings (single or double) are preserved as one token.</item>
///   <item>Script variables (<c>$VAR</c>), aliases, and context are applied before dispatch.</item>
/// </list>
/// </summary>
public sealed class ScriptRunner
{
    private readonly IScriptDispatcher _dispatcher;

    public ScriptRunner(IScriptDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Executes all commands in <paramref name="filePath"/>.
    /// </summary>
    /// <param name="filePath">Path to the <c>.beep</c> script file.</param>
    /// <param name="abortOnError">
    ///   When <see langword="true"/>, stop execution after the first failed command.
    ///   Defaults to <see langword="false"/> (continue on error).
    /// </param>
    /// <param name="context">Optional script context for tenant/topic prefix injection.</param>
    /// <param name="vars">Optional variable store for <c>$VAR</c> substitution.</param>
    /// <param name="aliases">Optional alias store for first-token alias expansion.</param>
    /// <param name="output">Optional output callback for error/status messages.</param>
    /// <param name="progress">Optional per-line progress callback.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A <see cref="ScriptStats"/> summary of the run.</returns>
    public async Task<ScriptStats> RunAsync(
        string                                       filePath,
        bool                                         abortOnError = false,
        ScriptContext?                               context      = null,
        ScriptVariables?                             vars         = null,
        CommandAliases?                              aliases      = null,
        Action<string>?                              output       = null,
        IProgress<(int Line, string Cmd, int Exit)>? progress     = null,
        CancellationToken                            ct           = default)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Script file not found: {filePath}");

        var sw       = Stopwatch.StartNew();
        int lineNum  = 0;
        int succeeded = 0;
        int failed   = 0;

        var rawLines = await File.ReadAllLinesAsync(filePath, ct).ConfigureAwait(false);

        foreach (var rawLine in rawLines)
        {
            ct.ThrowIfCancellationRequested();

            lineNum++;
            var line = rawLine.Trim();

            // Skip blank lines and comment lines
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
                continue;

            // Apply transformations in order: alias → variable expansion → context prefix
            if (aliases != null) line = aliases.Resolve(line);
            if (vars    != null) line = vars.Expand(line);
            if (context != null) line = context.ApplyTenantContext(line);
            if (context != null) line = context.ApplyTopicContext(line);

            var cmdArgs = ScriptShellSplit(line);
            if (cmdArgs.Length == 0) continue;

            int exitCode;
            try
            {
                exitCode = await _dispatcher.RunAsync(cmdArgs, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                output?.Invoke($"Error at line {lineNum} ({line}): {ex.Message}");
                exitCode = 1;
            }

            progress?.Report((lineNum, line, exitCode));

            if (exitCode == 0)
            {
                succeeded++;
            }
            else
            {
                failed++;
                if (abortOnError)
                {
                    output?.Invoke($"Script aborted at line {lineNum} (exit={exitCode}): {line}");
                    break;
                }
            }
        }

        sw.Stop();
        return new ScriptStats(lineNum, succeeded, failed, sw.Elapsed);
    }

    /// <summary>
    /// Splits a shell-like command line into tokens, respecting single and double quotes.
    /// </summary>
    internal static string[] ScriptShellSplit(string input)
    {
        var args      = new System.Collections.Generic.List<string>();
        var current   = new System.Text.StringBuilder();
        bool inSingle = false;
        bool inDouble = false;

        for (int i = 0; i < input.Length; i++)
        {
            var c = input[i];
            if (c == '\'' && !inDouble) { inSingle = !inSingle; continue; }
            if (c == '"'  && !inSingle) { inDouble = !inDouble; continue; }
            if (c == ' '  && !inSingle && !inDouble)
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

/// <summary>
/// Abstraction over command dispatch — lets <see cref="ScriptRunner"/> avoid a direct
/// dependency on the console project's <c>CommandDispatch</c>.
/// </summary>
public interface IScriptDispatcher
{
    Task<int> RunAsync(string[] args, CancellationToken ct = default);
}
