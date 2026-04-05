using System.Runtime.CompilerServices;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Auto-registers the SQLite provider factory when this assembly is loaded.
    /// </summary>
    internal static class SqliteModuleInit
    {
        [ModuleInitializer]
        public static void Initialize() =>
            BeepStreaming.RegisterProviderFactory("sqlite", new SqliteProviderFactory());
    }
}
