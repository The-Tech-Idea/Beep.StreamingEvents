using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TheTechIdea.Beep.StreamandEvents;

/// <summary>
/// Builds a <see cref="BeepStreamConfigFile"/> from host-specific configuration sources.
/// Hosts supply a simple key lookup delegate so the shared runtime bootstrap can stay
/// independent from any particular configuration framework.
/// </summary>
public static class BeepStreamHostConfiguration
{
    /// <summary>
    /// Derived from <see cref="BeepStreamConfigFile.AllKeys"/> — single source of truth for all
    /// canonical config keys and their host-specific aliases.
    /// Add new keys only in <c>BeepStreamConfigFile.Keys.cs</c>.
    /// </summary>
    public static IReadOnlyList<BeepStreamHostBinding> KnownBindings { get; } =
        BeepStreamConfigFile.AllKeys
            .Select(k => new BeepStreamHostBinding(k.Canonical, k.HostAliases))
            .ToList()
            .AsReadOnly();

    public static BeepStreamConfigFile CreateEffective(
        Func<string, string?> getValue,
        IEnumerable<string>? configFilePaths = null,
        string defaultStorageProvider = "memory")
    {
        ArgumentNullException.ThrowIfNull(getValue);

        var config = new BeepStreamConfigFile();
        foreach (var path in configFilePaths ?? BeepStreamConfigFile.GetDefaultNodeConfigSearchPaths())
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                config.MergeFrom(BeepStreamConfigFile.LoadJson(path));
        }

        config.MergeFrom(Create(getValue, config.GetString("storage.provider") ?? defaultStorageProvider));
        return config;
    }

    public static BeepStreamConfigFile Create(Func<string, string?> getValue, string defaultStorageProvider = "memory")
    {
        ArgumentNullException.ThrowIfNull(getValue);

        var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void Set(string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                props[key] = value;
        }

        string? First(params string[] keys)
        {
            foreach (var key in keys)
            {
                var value = getValue(key);
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }

            return null;
        }

        foreach (var binding in KnownBindings)
        {
            var value = First(binding.Aliases);
            if (string.Equals(binding.CanonicalKey, "storage.provider", StringComparison.OrdinalIgnoreCase))
                value ??= defaultStorageProvider;

            Set(binding.CanonicalKey, value);
        }

        return new BeepStreamConfigFile(props);
    }

    public static BeepStreamHostBinding? FindBinding(string canonicalKey)
    {
        if (string.IsNullOrWhiteSpace(canonicalKey))
            return null;

        return KnownBindings.FirstOrDefault(binding =>
            string.Equals(binding.CanonicalKey, canonicalKey, StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record BeepStreamHostBinding(string CanonicalKey, params string[] Aliases);