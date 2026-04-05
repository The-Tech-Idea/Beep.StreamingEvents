using System.Runtime.CompilerServices;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Auto-registers the PostgreSQL provider factory when this assembly is loaded.
    /// </summary>
    internal static class PostgreSqlModuleInit
    {
        [ModuleInitializer]
        public static void Initialize() =>
            BeepStreaming.RegisterProviderFactory("postgres", new PostgreSqlProviderFactory());
    }
}
