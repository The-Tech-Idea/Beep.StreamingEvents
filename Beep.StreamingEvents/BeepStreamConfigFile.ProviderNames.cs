using System;
using System.Linq;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class BeepStreamConfigFile
    {
        /// <summary>
        /// Config semantics: null or whitespace returns <c>null</c>.
        /// Strips whitespace, hyphens, and underscores; maps canonical aliases
        /// (e.g. <c>"in-memory"</c> → <c>"memory"</c>, <c>"mssql"</c> → <c>"sqlserver"</c>).
        /// Use at config-model call sites that preserve null to mean "not set".
        /// </summary>
        internal static string? NormalizeProviderNameForConfig(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            var compact = string.Concat(
                input.Trim().Where(ch => !char.IsWhiteSpace(ch) && ch != '-' && ch != '_'))
                .ToLowerInvariant();
            return ApplyProviderAliases(compact);
        }

        /// <summary>
        /// Registry semantics: null or whitespace returns <c>"memory"</c>.
        /// All config normalization rules apply (strip, lowercase, alias mapping).
        /// Use at factory and bootstrap call sites that require a non-null resolved provider name.
        /// </summary>
        internal static string NormalizeProviderNameForRegistry(string? input)
            => NormalizeProviderNameForConfig(input) ?? "memory";

        private static string ApplyProviderAliases(string compact) => compact switch
        {
            "inmemory" => "memory",
            "mssql"    => "sqlserver",
            _          => compact
        };
    }
}
