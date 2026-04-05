namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Options for the JSON-file-backed <see cref="JsonFileNodeRepository"/>.
    /// Bind from configuration section <c>NodeRepository</c>, for example:
    /// <code>
    ///   "NodeRepository": {
    ///     "ConfigDirectory": "./config",
    ///     "RegistryFilePath": null
    ///   }
    /// </code>
    /// </summary>
    public sealed class NodeRepositoryOptions
    {
        /// <summary>
        /// Directory where per-node JSON config files are written.
        /// Relative paths are resolved against <see cref="System.Directory.GetCurrentDirectory()"/>.
        /// Defaults to <c>./config</c>.
        /// </summary>
        public string ConfigDirectory { get; set; } = "./config";

        /// <summary>
        /// Explicit path to the node registry file (<c>beep-nodes.json</c>).
        /// Leave <see langword="null"/> to use the auto-resolved path cascade:
        /// current directory → <c>~/.beep/</c> → <c>/etc/beep/</c>.
        /// </summary>
        public string? RegistryFilePath { get; set; }
    }
}
