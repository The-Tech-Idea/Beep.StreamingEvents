using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace TheTechIdea.Beep.StreamandEvents.Script;

/// <summary>
/// Manages session variables ($VAR) and substitutes them in command lines.
/// </summary>
public sealed class ScriptVariables
{
    private readonly Dictionary<string, string> _vars =
        new(StringComparer.OrdinalIgnoreCase);

    public void Set(string name, string value) =>
        _vars[name.TrimStart('$')] = value;

    public string? Get(string name) =>
        _vars.TryGetValue(name.TrimStart('$'), out var v) ? v : null;

    public IReadOnlyDictionary<string, string> GetAll() => _vars;

    /// <summary>
    /// Replaces all $VAR tokens in <paramref name="line"/> with their values.
    /// Unknown variables expand to empty string and print a warning to stderr.
    /// </summary>
    public string Expand(string line)
    {
        return Regex.Replace(line, @"\$([A-Za-z_][A-Za-z0-9_]*)", m =>
        {
            var name = m.Groups[1].Value;
            if (_vars.TryGetValue(name, out var val)) return val;
            System.Console.Error.WriteLine($"[warn] undefined variable: ${name}");
            return "";
        });
    }
}
