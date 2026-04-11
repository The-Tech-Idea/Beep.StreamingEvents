namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Outcome of an <see cref="INodeAdminManager"/> operation.
    /// Never throws; errors are captured in <see cref="Error"/>.
    /// </summary>
    public sealed class NodeAdminResult
    {
        /// <summary><see langword="true"/> when the operation completed without error.</summary>
        public bool Success { get; init; }

        /// <summary>Human-readable error message when <see cref="Success"/> is false.</summary>
        public string? Error { get; init; }

        /// <summary>Node identifier affected by the operation.</summary>
        public string? NodeId { get; init; }

        /// <summary>
        /// Absolute path to the config file written or updated by the operation.
        /// Null when no file was produced (for example, query operations or remove without file-delete).
        /// </summary>
        public string? ConfigFilePath { get; init; }

        /// <summary>
        /// Creates a successful result for a node-admin operation.
        /// </summary>
        /// <param name="nodeId">Affected node identifier, when applicable.</param>
        /// <param name="configFilePath">Written or updated config path, when applicable.</param>
        /// <returns>A successful node-admin result.</returns>
        public static NodeAdminResult Ok(string? nodeId = null, string? configFilePath = null)
            => new() { Success = true, NodeId = nodeId, ConfigFilePath = configFilePath };

        /// <summary>
        /// Creates a failed result for a node-admin operation.
        /// </summary>
        /// <param name="error">Human-readable error description.</param>
        /// <param name="nodeId">Affected node identifier, when applicable.</param>
        /// <returns>A failed node-admin result.</returns>
        public static NodeAdminResult Fail(string error, string? nodeId = null)
            => new() { Success = false, Error = error, NodeId = nodeId };
    }
}