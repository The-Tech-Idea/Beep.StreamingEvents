using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Script;

/// <summary>
/// Manages per-session command history and persists it to ~/.beep/history.txt.
/// </summary>
public sealed class CommandHistory
{
    private const int MaxEntries = 1000;

    private readonly string _historyPath;
    private readonly List<string> _entries = new();

    public CommandHistory()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".beep");
        Directory.CreateDirectory(dir);
        _historyPath = Path.Combine(dir, "history.txt");
    }

    // ─────────────────────────────────────────────────────────────────────────

    public void Load()
    {
        if (!File.Exists(_historyPath)) return;
        try
        {
            var lines = File.ReadAllLines(_historyPath);
            // Take last MaxEntries
            foreach (var l in lines.TakeLast(MaxEntries))
                if (!string.IsNullOrWhiteSpace(l))
                    _entries.Add(l);
        }
        catch { /* best-effort */ }
    }

    public async Task SaveAsync()
    {
        try
        {
            await File.WriteAllLinesAsync(_historyPath,
                _entries.TakeLast(MaxEntries));
        }
        catch { /* best-effort */ }
    }

    public void Add(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        // Dedup: don't add if identical to last entry
        if (_entries.Count > 0 && _entries[^1] == line) return;
        _entries.Add(line);
        if (_entries.Count > MaxEntries)
            _entries.RemoveAt(0);
    }

    public void Clear() => _entries.Clear();

    public IReadOnlyList<string> GetAll()  => _entries;
    public IReadOnlyList<string> GetLast(int n) => _entries.TakeLast(n).ToList();

    /// <summary>Returns the entry at 1-based index, or null if out of range.</summary>
    public string? GetEntry(int index)
    {
        if (index < 1 || index > _entries.Count) return null;
        return _entries[index - 1];
    }

    /// <summary>Returns entries with their 1-based index numbers.</summary>
    public IEnumerable<(int Index, string Line)> GetIndexed(int last = 20) =>
        _entries.TakeLast(last)
                .Select((line, i) => (_entries.Count - last + i + 1, line));

    /// <summary>Returns the full list as a <see cref="List{T}"/> for ReadLine integration.</summary>
    public List<string> ToReadLineList() => new(_entries);
}
