using System;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents.GeoReplication;

/// <summary>
/// Built-in conflict resolvers for geo-replicated messages.
/// </summary>
public static class ConflictResolvers
{
    /// <summary>
    /// Returns the message with the later timestamp (from <c>x-event-id</c> header or offset).
    /// On tie, the remote message wins to favour propagation.
    /// </summary>
    public static readonly IConflictResolver LastWriterWins = new LastWriterWinsResolver();

    /// <summary>
    /// Always returns the message that originated from the designated primary cluster.
    /// Requires the <see cref="StreamHeaderNames.OriginCluster"/> header to be set on both messages.
    /// Falls back to <see cref="LastWriterWins"/> when the origin cannot be determined.
    /// </summary>
    /// <param name="primaryClusterId">The cluster ID whose messages always win.</param>
    public static IConflictResolver OriginClusterWins(string primaryClusterId)
        => new OriginClusterWinsResolver(primaryClusterId);

    // ── Implementations ──────────────────────────────────────────────────────

    private sealed class LastWriterWinsResolver : IConflictResolver
    {
        public BrokerMessage Resolve(BrokerMessage local, BrokerMessage remote)
        {
            ArgumentNullException.ThrowIfNull(local);
            ArgumentNullException.ThrowIfNull(remote);

            // Higher offset implies later write; tie-break in favour of remote (propagation)
            return remote.Offset >= local.Offset ? remote : local;
        }
    }

    private sealed class OriginClusterWinsResolver : IConflictResolver
    {
        private readonly string _primaryClusterId;

        public OriginClusterWinsResolver(string primaryClusterId)
        {
            if (string.IsNullOrWhiteSpace(primaryClusterId))
                throw new ArgumentException("Primary cluster ID is required.", nameof(primaryClusterId));
            _primaryClusterId = primaryClusterId;
        }

        public BrokerMessage Resolve(BrokerMessage local, BrokerMessage remote)
        {
            ArgumentNullException.ThrowIfNull(local);
            ArgumentNullException.ThrowIfNull(remote);

            var localOrigin = local.Headers is not null &&
                local.Headers.TryGetValue(StreamHeaderNames.OriginCluster, out var lo) ? lo : null;
            var remoteOrigin = remote.Headers is not null &&
                remote.Headers.TryGetValue(StreamHeaderNames.OriginCluster, out var ro) ? ro : null;

            // If the local message came from the primary, keep it
            if (string.Equals(localOrigin, _primaryClusterId, StringComparison.OrdinalIgnoreCase))
                return local;

            // If the remote message came from the primary, accept it
            if (string.Equals(remoteOrigin, _primaryClusterId, StringComparison.OrdinalIgnoreCase))
                return remote;

            // Neither is from the primary — fall back to last-writer-wins (by offset)
            return remote.Offset >= local.Offset ? remote : local;
        }
    }
}
