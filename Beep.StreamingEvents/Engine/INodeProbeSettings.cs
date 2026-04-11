namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Probe timing settings used by node-registry background synchronization.
    /// </summary>
    public interface INodeProbeSettings
    {
        /// <summary>
        /// Seconds between probes.
        /// Return 30 when the backend has no configured value.
        /// </summary>
        int ProbeIntervalSeconds { get; }

        /// <summary>
        /// Per-probe HTTP timeout in seconds.
        /// Return 5 when the backend has no configured value.
        /// </summary>
        int ProbeTimeoutSeconds { get; }
    }
}