using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Prefix-based implementation of <see cref="ITenantTopicResolver"/>.
    /// Maps logical topics to physical names using the pattern: <c>{tenantId}.{logicalTopic}</c>.
    /// Tracks registered topics per tenant for enumeration via <see cref="GetTopicsForTenant"/>.
    /// </summary>
    public sealed class PrefixTenantTopicResolver : ITenantTopicResolver
    {
        private readonly string _separator;
        private readonly ConcurrentDictionary<string, HashSet<string>> _tenantTopics = new(StringComparer.Ordinal);

        /// <summary>
        /// Initializes a new instance with the specified separator between tenant ID and logical name.
        /// </summary>
        /// <param name="separator">Separator inserted between tenant ID and topic name. Defaults to ".".</param>
        public PrefixTenantTopicResolver(string separator = ".")
        {
            _separator = separator ?? throw new ArgumentNullException(nameof(separator));
        }

        /// <inheritdoc />
        public string Resolve(string tenantId, string logicalTopic)
        {
            if (string.IsNullOrWhiteSpace(tenantId)) throw new ArgumentException("tenantId is required.", nameof(tenantId));
            if (string.IsNullOrWhiteSpace(logicalTopic)) throw new ArgumentException("logicalTopic is required.", nameof(logicalTopic));

            var physical = $"{tenantId}{_separator}{logicalTopic}";

            // Track the mapping
            var topics = _tenantTopics.GetOrAdd(tenantId, _ => new HashSet<string>(StringComparer.Ordinal));
            lock (topics) { topics.Add(physical); }

            return physical;
        }

        /// <inheritdoc />
        public string ResolveConsumerGroup(string tenantId, string consumerGroup)
        {
            if (string.IsNullOrWhiteSpace(tenantId)) throw new ArgumentException("tenantId is required.", nameof(tenantId));
            if (string.IsNullOrWhiteSpace(consumerGroup)) throw new ArgumentException("consumerGroup is required.", nameof(consumerGroup));

            return $"{tenantId}{_separator}{consumerGroup}";
        }

        /// <inheritdoc />
        public string? ParseTenantId(string physicalTopic)
        {
            if (string.IsNullOrWhiteSpace(physicalTopic)) return null;

            var idx = physicalTopic.IndexOf(_separator, StringComparison.Ordinal);
            return idx > 0 ? physicalTopic.Substring(0, idx) : null;
        }

        /// <inheritdoc />
        public IReadOnlyList<string> GetTopicsForTenant(string tenantId)
        {
            if (_tenantTopics.TryGetValue(tenantId, out var topics))
            {
                lock (topics) { return topics.ToList(); }
            }
            return Array.Empty<string>();
        }

        /// <summary>Removes all tracked tenant-topic mappings (test helper).</summary>
        public void Clear() => _tenantTopics.Clear();
    }
}
