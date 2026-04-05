namespace TheTechIdea.Beep.StreamandEvents.GeoReplication;

/// <summary>
/// User-provided conflict resolver for active-active geo-replication.
/// Implementations receive the locally stored message and the incoming remote message,
/// and must return the winning version.
/// </summary>
public interface IConflictResolver
{
    /// <summary>
    /// Resolves a conflict between a local and a remote message for the same logical key.
    /// </summary>
    /// <param name="local">The message already present in the local cluster.</param>
    /// <param name="remote">The incoming message from the remote cluster.</param>
    /// <returns>The message that should be kept (either <paramref name="local"/> or <paramref name="remote"/>,
    /// or a merged result).</returns>
    BrokerMessage Resolve(BrokerMessage local, BrokerMessage remote);
}
