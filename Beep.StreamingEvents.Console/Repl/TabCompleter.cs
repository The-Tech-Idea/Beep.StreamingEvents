using Microsoft.Extensions.DependencyInjection;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Repl;

/// <summary>
/// Registers a tab-completion handler with the ReadLine library.
/// Completion is context-aware: root verbs → sub-commands → flag values → live topic names.
/// </summary>
internal static class TabCompleter
{
    // ── Live-data cache (populated async at startup; Tab never blocks) ────────
    private static string[] _cachedTopics = Array.Empty<string>();
    private static string[] _cachedGroups = Array.Empty<string>();

    // ── Static completion tables ──────────────────────────────────────────────
    private static readonly string[] _rootVerbs =
    {
        "node", "topic", "produce", "consume", "stream",
        "cg", "dlq", "schema", "saga", "outbox",
        "tenant", "cluster", "storage", "health", "metrics",
        "connector", "geo", "kv", "object", "ratelimit",
        "quota", "schedule", "query", "function", "encryption",
        // REPL meta-commands
        "run", "help", "clear", "history", "exit", "quit",
        "use", "unuse", "set", "env", "alias", "aliases", "version", "time"
    };

    private static readonly Dictionary<string, string[]> _subCmds =
        new(StringComparer.OrdinalIgnoreCase)
        {
            { "node",         new[] { "start", "stop", "status", "config", "reset", "export" } },
            { "node config",  new[] { "show", "set" } },
            { "topic",        new[] { "create", "list", "describe", "delete", "alter", "purge", "offsets", "import", "export" } },
            { "cg",           new[] { "list", "describe", "delete", "reset", "seek", "lag", "watch", "members" } },
            { "dlq",          new[] { "list", "inspect", "replay", "purge", "watch", "stats" } },
            { "schema",       new[] { "list", "get", "register", "validate", "compat", "versions", "delete", "export", "import" } },
            { "saga",         new[] { "list", "describe", "cancel", "retry", "watch", "stats" } },
            { "outbox",       new[] { "pending", "dispatch", "abandon", "stats" } },
            { "tenant",       new[] { "list", "describe", "register", "suspend", "activate", "retire", "streams", "events" } },
            { "cluster",      new[] { "init", "join", "status", "nodes", "leader", "rebalance", "failover", "topology" } },
            { "cluster nodes",new[] { "list", "add", "remove" } },
            { "storage",      new[] { "status", "switch", "migrate", "verify", "init", "backup", "restore", "list-providers" } },
            { "metrics",      new[] { "show", "serve" } },
            { "use",          new[] { "node", "tenant", "topic" } },

            // R3 Phase 16–22
            { "connector",    new[] { "list", "status", "create", "delete", "pause", "resume", "restart", "types", "health" } },
            { "geo",          new[] { "cluster", "policy", "pause", "resume", "failover" } },
            { "geo cluster",  new[] { "list", "register", "remove" } },
            { "geo policy",   new[] { "list", "create", "delete", "status" } },
            { "kv",           new[] { "bucket", "get", "put", "keys" } },
            { "kv bucket",    new[] { "list", "create", "delete", "status" } },
            { "object",       new[] { "bucket" } },
            { "object bucket",new[] { "list", "create", "delete", "status" } },
            { "ratelimit",    new[] { "get", "set", "remove" } },
            { "quota",        new[] { "get", "set", "usage" } },
            { "schedule",     new[] { "list", "cancel" } },
            { "query",        new[] { "exec", "explain", "repl", "continuous" } },
            { "query continuous", new[] { "list", "drop" } },
            { "function",     new[] { "list", "status", "deploy", "start", "stop", "pause", "resume", "delete" } },
            { "encryption",   new[] { "key", "topic" } },
            { "encryption key",   new[] { "list", "generate", "rotate", "delete" } },
            { "encryption topic", new[] { "get", "set" } },
        };

    private static readonly string[] _formats   = { "table", "json", "yaml", "prometheus", "csv" };
    private static readonly string[] _providers  = { "inmemory", "sqlite", "litedb", "sqlserver", "postgres", "redis" };
    private static readonly string[] _commonFlags =
    {
        "--help", "--format", "--topic", "--group",
        "--provider", "--output", "--watch", "--tenant"
    };

    // ── Public API ────────────────────────────────────────────────────────────

    /// <summary>Registers the completion handler with ReadLine. Call once at REPL startup.</summary>
    public static void Register() => ReadLine.AutoCompletionHandler = _handler;

    // Singleton handler instance
    private static readonly BeepAutoCompleteHandler _handler = new();

    /// <summary>IAutoCompleteHandler implementation that delegates to TabCompleter.Complete.</summary>
    private sealed class BeepAutoCompleteHandler : IAutoCompleteHandler
    {
        public char[] Separators { get; set; } = new[] { ' ' };
        public string[] GetSuggestions(string text, int index) => Complete(text, index);
    }

    /// <summary>Refreshes the cached topic list from the live storage provider.</summary>
    public static async Task RefreshTopicsAsync()
    {
        try
        {
            var storage = PlatformHost.Services.GetService<IStreamStorageProvider>();
            if (storage == null) return;
            var topics = await storage.ListTopicsAsync(default).ConfigureAwait(false);
            _cachedTopics = topics?.ToArray() ?? Array.Empty<string>();
        }
        catch { /* best-effort — never break the REPL startup */ }
    }

    /// <summary>
    /// Clears the group cache (group list is not directly available from IStreamStorageProvider).
    /// Kept for symmetry; can be called after consumer-group changes.
    /// </summary>
    public static void ClearGroupCache() => _cachedGroups = Array.Empty<string>();

    // ── Core completion logic ─────────────────────────────────────────────────

    private static string[] Complete(string text, int pos)
    {
        // Constrain to cursor position
        var line = (pos >= 0 && pos <= text.Length) ? text[..pos] : text;
        bool endsWithSpace = line.Length > 0 && line[^1] == ' ';

        var tokens = SplitTokens(line);

        // The token being actively completed (partial prefix)
        string partial = endsWithSpace ? "" : (tokens.Count > 0 ? tokens[^1] : "");

        // Tokens that are already fully typed
        var completed = endsWithSpace
            ? tokens
            : (tokens.Count > 1 ? tokens.GetRange(0, tokens.Count - 1) : new List<string>());

        // ── Root level ────────────────────────────────────────────────────────
        if (completed.Count == 0)
            return Filter(_rootVerbs, partial);

        var verb = completed[0];

        // ── --flag value completions ──────────────────────────────────────────
        if (completed.Count > 0)
        {
            var lastCompleted = completed[^1];
            if (lastCompleted.Equals("--format", StringComparison.OrdinalIgnoreCase))
                return Filter(_formats, partial);
            if (lastCompleted.Equals("--provider", StringComparison.OrdinalIgnoreCase))
                return Filter(_providers, partial);
            if (lastCompleted.Equals("--topic", StringComparison.OrdinalIgnoreCase))
                return Filter(_cachedTopics, partial);
            if (lastCompleted.Equals("--group", StringComparison.OrdinalIgnoreCase))
                return Filter(_cachedGroups, partial);
        }

        // ── Sub-command completions ("verb sub") ──────────────────────────────
        if (completed.Count == 1)
        {
            // Try looking up two-level key first (for symmetry with node config)
            if (_subCmds.TryGetValue(verb, out var subs))
                return Filter(subs, partial);
        }
        else if (completed.Count >= 2)
        {
            var key = $"{verb} {completed[1]}";
            if (_subCmds.TryGetValue(key, out var deepSubs))
                return Filter(deepSubs, partial);
        }

        // ── Partial flag completions ──────────────────────────────────────────
        if (partial.StartsWith('-'))
            return Filter(_commonFlags, partial);

        return Array.Empty<string>();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static string[] Filter(string[] candidates, string prefix)
    {
        if (string.IsNullOrEmpty(prefix))
            return candidates;
        return candidates
            .Where(c => c.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    private static List<string> SplitTokens(string line)
    {
        var tokens = new List<string>();
        var cur = new System.Text.StringBuilder();
        bool inDouble = false;
        foreach (var c in line)
        {
            if (c == '"') { inDouble = !inDouble; continue; }
            if (c == ' ' && !inDouble)
            {
                if (cur.Length > 0) { tokens.Add(cur.ToString()); cur.Clear(); }
                continue;
            }
            cur.Append(c);
        }
        if (cur.Length > 0) tokens.Add(cur.ToString());
        return tokens;
    }
}
