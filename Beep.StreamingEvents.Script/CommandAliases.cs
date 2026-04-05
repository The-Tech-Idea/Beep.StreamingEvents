using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Script;

/// <summary>
/// Manages short command aliases. Replaces the first token of an input line
/// when it matches a registered alias.
/// </summary>
public sealed class CommandAliases
{
    private readonly Dictionary<string, string> _aliases =
        new(StringComparer.OrdinalIgnoreCase);

    public void Define(string shortForm, string expansion) =>
        _aliases[shortForm.Trim()] = expansion.Trim();

    public IReadOnlyDictionary<string, string> GetAll() => _aliases;

    /// <summary>
    /// If the first token of <paramref name="input"/> matches an alias, replace it
    /// with the expansion and return the modified line; otherwise return unchanged.
    /// </summary>
    public string Resolve(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return input;
        var spaceIdx = input.IndexOf(' ');
        var firstToken = spaceIdx < 0 ? input : input[..spaceIdx];
        if (!_aliases.TryGetValue(firstToken, out var expansion)) return input;
        return spaceIdx < 0 ? expansion : expansion + input[spaceIdx..];
    }
}
